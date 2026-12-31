using System.Numerics;
using Dustline.Engine.Graphics.DirectX12.Commands;
using Dustline.Engine.Graphics.DirectX12.Materials;
using Dustline.Engine.Graphics.DirectX12.Pipeline;
using Dustline.Engine.Graphics.DirectX12.Textures;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Scene;
using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Resources;

internal sealed class TexturedScene : IDisposable
{
    internal sealed record Part(GpuTexturedMeshBuffer Mesh, GpuMaterial Material);
    private sealed record Batch(Matrix4x4[] Worlds, AxisAlignedBox[] Bounds, Part[][] Levels, float MaxDistance);

    private const int MaxSprites = 1024;
    // The viewer's own models get the nearest slice of the depth buffer, so no wall can ever cut into them.
    private const float ViewModelDepth = 0.05f;

    private readonly List<Batch> _batches = [];
    private readonly List<IDisposable> _owned = [];
    private readonly SolidGeometryPipeline _pipeline;
    private readonly ShaderVisibleSrvHeap _heap;
    private readonly FrameInstanceBufferRing _instances;
    private readonly Matrix4x4[] _visible;
    private readonly GpuDescriptorHandle _sunDepth;
    private readonly IndoorLampBuffer _lamps;
    private readonly MovingModels _moving;
    private readonly FrameInstanceBufferRing _sprites;
    private readonly FrameConstantBufferRing _viewModelConstants;

    public TexturedScene(ID3D12Device device, CommandSubmissionContext commands, string shader,
        string root, IEnumerable<ModelInstances> models, LevelEnvironment environment,
        IReadOnlyList<LoadedModelAsset> movingModels)
    {
        Environment = environment;
        var staging = new List<IDisposable>();
        try
        {
            _pipeline = Own(new SolidGeometryPipeline(device, shader, textured: true));
            _heap = Own(new ShaderVisibleSrvHeap(device));
            var textures = Own(new GpuTextureLibrary(device, root));
            var materials = Own(new GpuMaterialLibrary(device, _heap, textures));
            Part[][][] movingParts = [];
            commands.ExecuteImmediateAndWait(list =>
            {
                Part[][] Upload(LoadedModelAsset model)
                {
                    textures.RegisterPreDecoded(model.EmbeddedTextures);
                    return model.LodLevels.Select(level => level.Parts.Select(part =>
                        new Part(Own(GpuTexturedMeshBuffer.RecordUpload(device, list, part, staging)),
                            materials.GetOrCreate(part.Material, list, staging))).ToArray()).ToArray();
                }

                foreach (var instances in models)
                {
                    var (model, worlds) = instances;
                    var levels = Upload(model);
                    _batches.Add(new(worlds, worlds.Select(w => model.ComputeWorldBounds(w)).ToArray(), levels, instances.MaxDistanceMeters));
                }
                movingParts = [.. movingModels.Select(Upload)];
            });
            textures.ForgetPreDecoded();
            foreach (string warning in textures.MissingTextureWarnings)
            {
                Console.Error.WriteLine(warning);
            }
            _moving = Own(new MovingModels(device, commands.FramesInFlight, _pipeline, movingParts));
            _sprites = Own(new FrameInstanceBufferRing(device, commands.FramesInFlight, MaxSprites));
            _viewModelConstants = Own(new FrameConstantBufferRing(device, commands.FramesInFlight));
            int capacity = _batches.Sum(batch => batch.Worlds.Length);
            _instances = Own(new FrameInstanceBufferRing(device, commands.FramesInFlight, capacity));
            _visible = new Matrix4x4[capacity];
            _lamps = Own(new IndoorLampBuffer(device, environment));

            var shadowMap = Own(new DepthStencilBuffer(device));
            int slot = _heap.AllocateBlock(2);
            _sunDepth = _heap.GetGpuHandle(slot);
            BakeSunDepth(device, commands, shadowMap, slot);
            _moving.DepthMap.CreateShaderView(_heap.GetCpuHandle(slot + 1));
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            foreach (var resource in staging)
            {
                resource.Dispose();
            }
        }
    }

    /// <summary>Sun, haze and rooms this scene was built for.</summary>
    public LevelEnvironment Environment { get; }

    private void BakeSunDepth(ID3D12Device device, CommandSubmissionContext commands, DepthStencilBuffer map, int descriptor)
    {
        const int size = 4096;
        map.Resize(size, size);
        using var buffer = new FrameConstantBufferRing(device, 1);
        var projection = SceneFrameConstants.CreateSunProjection(Environment.SunDirection);
        var constants = new SceneFrameConstants { ViewProjection = projection };
        ulong address = buffer.WriteFrame(0, constants);

        // Slot zero is safe to reuse once the immediate fence completes. The sun and props are static.
        commands.ExecuteImmediateAndWait(list =>
        {
            list.OMSetRenderTargets(Array.Empty<CpuDescriptorHandle>(), map.DsvHandle);
            list.ClearDepthStencilView(map.DsvHandle, ClearFlags.Depth, 1f, 0);
            list.RSSetViewport(new Vortice.Mathematics.Viewport(0, 0, size, size, 0, 1));
            list.RSSetScissorRect(new Vortice.RawRect(0, 0, size, size));
            list.IASetPrimitiveTopology(Vortice.Direct3D.PrimitiveTopology.TriangleList);
            Draw(list, 0, address, projection, Vector3.Zero, [], out _, out _, shadowPass: true);
            list.ResourceBarrierTransition(map.Texture, ResourceStates.DepthWrite, ResourceStates.PixelShaderResource);
        });
        map.CreateShaderView(_heap.GetCpuHandle(descriptor));
    }

    private T Own<T>(T resource) where T : IDisposable
    {
        _owned.Add(resource);
        return resource;
    }

    public void Dispose()
    {
        for (int i = _owned.Count - 1; i >= 0; i--)
        {
            _owned[i].Dispose();
        }
        _owned.Clear();
    }

    /// <summary>
    /// Uploads this frame's moving models and draws their sun shadow. Call it before <see cref="Draw"/>, which
    /// has to bind its own render target and viewport afterwards.
    /// </summary>
    public void PrepareMovingModels(ID3D12GraphicsCommandList list, int slot, DynamicModel[] moving, Vector3 eye)
    {
        _moving.BeginFrame(slot, moving, Environment.SunDirection, eye);
        BindScene(list, _moving.SunConstantsAddress);
        _moving.DrawShadow(list, slot, moving, eye);
    }

    /// <summary>Draws what the viewer holds, in front of everything. Call it after <see cref="Draw"/>, which binds the lights.</summary>
    /// <param name="list">The open command list.</param>
    /// <param name="slot">The frame's slot.</param>
    /// <param name="constants">Frame constants with the projection for these models.</param>
    /// <param name="moving">All moving models of the frame.</param>
    /// <param name="viewport">The whole viewport.</param>
    /// <param name="calls">Counts draw calls.</param>
    /// <param name="triangles">Counts triangles.</param>
    public void DrawViewModels(ID3D12GraphicsCommandList list, int slot, in SceneFrameConstants constants, DynamicModel[] moving,
        Vortice.Mathematics.Viewport viewport, ref int calls, ref int triangles)
    {
        list.RSSetViewport(new Vortice.Mathematics.Viewport(viewport.X, viewport.Y, viewport.Width, viewport.Height, 0f, ViewModelDepth));
        list.SetGraphicsRootConstantBufferView(0, _viewModelConstants.WriteFrame(slot, constants));
        _moving.Draw(list, slot, moving, constants.CameraWorldPositionAndMaxFog.AsVector3(),
            ViewFrustum.FromViewProjection(constants.ViewProjection), MovingModels.ModelPass.ViewModel, ref calls, ref triangles);
        list.RSSetViewport(viewport);
    }

    /// <summary>Draws effects over the finished scene.</summary>
    public void DrawSprites(ID3D12GraphicsCommandList list, int slot, ulong frameAddress, ArraySegment<EffectSprite> sprites, ref int calls)
    {
        if (sprites.Count == 0)
        {
            return;
        }

        // A sprite has the size of a matrix, so it travels in the same kind of buffer.
        _sprites.WriteBatch(slot, 0, System.Runtime.InteropServices.MemoryMarshal.Cast<EffectSprite, Matrix4x4>(sprites.AsSpan()));
        list.SetPipelineState(_pipeline.SpriteState!);
        list.SetGraphicsRootConstantBufferView(0, frameAddress);
        list.SetGraphicsRootShaderResourceView(4, _sprites.GetFrameGpuBaseAddress(slot));
        list.DrawInstanced(6, (uint)sprites.Count, 0, 0);
        calls++;
    }

    private void BindScene(ID3D12GraphicsCommandList list, ulong frameAddress)
    {
        list.SetGraphicsRootSignature(_pipeline.RootSignature);
        list.SetDescriptorHeaps(_heap.Heap);
        list.SetGraphicsRootConstantBufferView(0, frameAddress);
    }

    public void Draw(ID3D12GraphicsCommandList list, int slot, ulong frameAddress, Matrix4x4 viewProjection,
        Vector3 eye, DynamicModel[] moving, out int calls, out int triangles, bool shadowPass = false)
    {
        list.SetPipelineState(shadowPass ? _pipeline.ShadowState! : _pipeline.PipelineState);
        BindScene(list, frameAddress);
        list.SetGraphicsRootShaderResourceView(4, _instances.GetFrameGpuBaseAddress(slot));
        if (!shadowPass)
        {
            list.SetGraphicsRootDescriptorTable(5, _sunDepth);
            list.SetGraphicsRootConstantBufferView(6, _lamps.GpuAddress);
            list.SetGraphicsRootConstantBufferView(7, _moving.SunConstantsAddress);
        }
        var frustum = ViewFrustum.FromViewProjection(viewProjection);
        int count = 0;
        calls = triangles = 0;
        foreach (var batch in _batches)
        {
            for (int lod = 0; lod < batch.Levels.Length; lod++)
            {
                int first = count;
                for (int i = 0; i < batch.Worlds.Length; i++)
                {
                    ref readonly var world = ref batch.Worlds[i];
                    int selected = shadowPass ? 0 : LoadedModelAsset.SelectLodIndex(batch.Levels.Length, Vector3.Distance(eye, world.Translation),
                        far: batch.MaxDistance);
                    if (selected == lod
                        && frustum.Intersects(batch.Bounds[i]))
                    {
                        _visible[count++] = world;
                    }
                }
                if (first == count)
                {
                    continue;
                }

                list.SetGraphicsRoot32BitConstant(2, (uint)first, 0);
                foreach (var part in batch.Levels[lod])
                {
                    list.SetGraphicsRootConstantBufferView(1, part.Material.ConstantBufferGpuAddress);
                    list.SetGraphicsRootDescriptorTable(3, part.Material.TextureTableGpuHandle);
                    list.IASetVertexBuffers(0, part.Mesh.VertexBufferView);
                    list.IASetIndexBuffer(part.Mesh.IndexBufferView);
                    list.DrawIndexedInstanced((uint)part.Mesh.IndexCount, (uint)(count - first), 0, 0, 0);
                    calls++;
                    triangles += part.Mesh.TriangleCount * (count - first);
                }
            }
        }
        if (!shadowPass)
        {
            _moving.Draw(list, slot, moving, eye, frustum, MovingModels.ModelPass.Scene, ref calls, ref triangles);
            list.SetPipelineState(_pipeline.SkyState!);
            list.DrawInstanced(36, 1, 0, 0);
            calls++;
            triangles += 12;
        }
        // BeginFrame waited on this slot's fence. SubmitFrame will see the complete packed range.
        if (count > 0)
        {
            _instances.WriteBatch(slot, 0, _visible.AsSpan(0, count));
        }
    }
}
