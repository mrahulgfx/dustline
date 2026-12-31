using System.Numerics;
using Dustline.Engine.Graphics.DirectX12.Pipeline;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Resources.Models;
using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Resources;

/// <summary>
/// Draws models that move, rigid or skinned, and the sun shadow they cast. The static shadow map is baked once,
/// so moving casters get a smaller map around the eye that is redrawn every frame.
/// </summary>
internal sealed class MovingModels : IDisposable
{
    // At most 46 soldiers of 88 joints in one frame.
    private const int MaxMatrices = 4096;
    private const int MaxModels = 256;
    private const int ShadowMapSize = 2048;
    private const float ShadowWidthMeters = 48f;
    private const float FirstLodMeters = 10f;
    private const float SecondLodMeters = 25f;

    /// <summary>What a round over the moving models is for.</summary>
    public enum ModelPass
    {
        Shadow,
        Scene,
        ViewModel
    }

    private readonly SolidGeometryPipeline _pipeline;
    private readonly TexturedScene.Part[][][] _models;
    private readonly FrameInstanceBufferRing _matrices;
    private readonly FrameConstantBufferRing _sunConstants;
    private readonly int[] _firstMatrix = new int[MaxModels];
    private ViewFrustum _sunVolume;
    private ResourceStates _depthState = ResourceStates.DepthWrite;

    public MovingModels(ID3D12Device device, int framesInFlight, SolidGeometryPipeline pipeline, TexturedScene.Part[][][] models)
    {
        _pipeline = pipeline;
        _models = models;
        DepthMap = new DepthStencilBuffer(device);
        DepthMap.Resize(ShadowMapSize, ShadowMapSize);
        _matrices = new FrameInstanceBufferRing(device, framesInFlight, MaxMatrices);
        _sunConstants = new FrameConstantBufferRing(device, framesInFlight);
    }

    /// <summary>Depth of moving models seen from the sun.</summary>
    public DepthStencilBuffer DepthMap { get; }

    /// <summary>Frame constants whose view-projection is the sun's, for <c>b4</c>.</summary>
    public ulong SunConstantsAddress { get; private set; }

    /// <summary>Uploads all matrices and aims the shadow map at the eye.</summary>
    public void BeginFrame(int slot, DynamicModel[] moving, Vector3 sunDirection, Vector3 eye)
    {
        if (moving.Length > MaxModels)
        {
            throw new InvalidOperationException($"At most {MaxModels} moving models can be drawn, got {moving.Length}.");
        }

        int next = 0;
        for (int i = 0; i < moving.Length; i++)
        {
            _firstMatrix[i] = next;
            _matrices.WriteBatch(slot, next, moving[i].Matrices);
            next += moving[i].Matrices.Length;
        }

        // Whole texels only, or shadow edges would shimmer as the eye moves.
        Matrix4x4 view = Matrix4x4.CreateLookAt(sunDirection * 200f, Vector3.Zero, Vector3.UnitY);
        Vector3 centre = Vector3.Transform(eye, view);
        const float texel = ShadowWidthMeters / ShadowMapSize;
        float x = MathF.Round(centre.X / texel) * texel;
        float y = MathF.Round(centre.Y / texel) * texel;
        const float half = ShadowWidthMeters / 2f;
        Matrix4x4 projection = view * Matrix4x4.CreateOrthographicOffCenter(x - half, x + half, y - half, y + half, 1f, 400f);
        _sunVolume = ViewFrustum.FromViewProjection(projection);
        SunConstantsAddress = _sunConstants.WriteFrame(slot, new SceneFrameConstants { ViewProjection = projection });
    }

    /// <summary>Redraws the shadow map. The scene's root signature and sun constants must be bound.</summary>
    public void DrawShadow(ID3D12GraphicsCommandList list, int slot, DynamicModel[] moving, Vector3 eye)
    {
        if (_depthState != ResourceStates.DepthWrite)
        {
            list.ResourceBarrierTransition(DepthMap.Texture, _depthState, ResourceStates.DepthWrite);
        }

        list.OMSetRenderTargets(Array.Empty<CpuDescriptorHandle>(), DepthMap.DsvHandle);
        list.ClearDepthStencilView(DepthMap.DsvHandle, ClearFlags.Depth, 1f, 0);
        list.RSSetViewport(new Vortice.Mathematics.Viewport(0, 0, ShadowMapSize, ShadowMapSize, 0, 1));
        list.RSSetScissorRect(new Vortice.RawRect(0, 0, ShadowMapSize, ShadowMapSize));
        int calls = 0;
        int triangles = 0;
        Draw(list, slot, moving, eye, _sunVolume, ModelPass.Shadow, ref calls, ref triangles);
        list.ResourceBarrierTransition(DepthMap.Texture, ResourceStates.DepthWrite, ResourceStates.PixelShaderResource);
        _depthState = ResourceStates.PixelShaderResource;
    }

    /// <summary>Draws every model that belongs to the pass and whose sphere touches <paramref name="volume"/>.</summary>
    public void Draw(ID3D12GraphicsCommandList list, int slot, DynamicModel[] moving, Vector3 eye, in ViewFrustum volume,
        ModelPass pass, ref int calls, ref int triangles)
    {
        list.SetGraphicsRootShaderResourceView(4, _matrices.GetFrameGpuBaseAddress(slot));
        for (int i = 0; i < moving.Length; i++)
        {
            DynamicModel model = moving[i];
            if (model.IsViewModel != (pass == ModelPass.ViewModel))
            {
                continue;
            }

            var radius = new Vector3(model.RadiusMeters);
            if (!volume.Intersects(new AxisAlignedBox(model.Centre - radius, model.Centre + radius)))
            {
                continue;
            }

            TexturedScene.Part[][] levels = _models[model.ModelIndex];
            int lod = LoadedModelAsset.SelectLodIndex(levels.Length, Vector3.Distance(eye, model.Centre), FirstLodMeters, SecondLodMeters);
            if (lod < 0)
            {
                continue;
            }

            list.SetGraphicsRoot32BitConstant(2, (uint)_firstMatrix[i], 0);
            foreach (TexturedScene.Part part in levels[lod])
            {
                bool shadowPass = pass == ModelPass.Shadow;
                bool skinned = part.Mesh.InfluenceBufferView.SizeInBytes > 0;
                list.SetPipelineState((skinned, shadowPass) switch
                {
                    (true, true) => _pipeline.SkinnedShadowState!,
                    (true, false) => _pipeline.SkinnedState!,
                    (false, true) => _pipeline.ShadowState!,
                    (false, false) => _pipeline.PipelineState
                });
                list.SetGraphicsRootConstantBufferView(1, part.Material.ConstantBufferGpuAddress);
                list.SetGraphicsRootDescriptorTable(3, part.Material.TextureTableGpuHandle);
                list.IASetVertexBuffers(0, part.Mesh.VertexBufferView);
                if (skinned)
                {
                    list.IASetVertexBuffers(1, part.Mesh.InfluenceBufferView);
                }

                list.IASetIndexBuffer(part.Mesh.IndexBufferView);
                list.DrawIndexedInstanced((uint)part.Mesh.IndexCount, 1, 0, 0, 0);
                calls++;
                triangles += part.Mesh.TriangleCount;
            }
        }
    }

    public void Dispose()
    {
        _sunConstants.Dispose();
        _matrices.Dispose();
        DepthMap.Dispose();
    }
}
