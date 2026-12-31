using System.Numerics;
using System.Runtime.InteropServices;
using Dustline.Engine.Graphics.DirectX12.Commands;
using Dustline.Engine.Graphics.DirectX12.Pipeline;
using Dustline.Engine.Graphics.DirectX12.Presentation;
using Dustline.Engine.Graphics.DirectX12.Resources;
using Dustline.Engine.Graphics.DirectX12.Textures;
using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Textures;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Dustline.Engine.Graphics.DirectX12.Overlay;

/// <summary>Draws the HUD and the menus over the finished picture, with a pipeline and a font picture of its own.</summary>
internal sealed class OverlayRenderer : IDisposable
{
    private const int MaxQuads = 2048;

    private readonly List<IDisposable> _owned = [];
    private readonly ID3D12RootSignature _rootSignature;
    private readonly ID3D12PipelineState _pipelineState;
    private readonly ShaderVisibleSrvHeap _heap;
    private readonly GpuDescriptorHandle _letters;
    private readonly FrameInstanceBufferRing _quads;

    public OverlayRenderer(ID3D12Device device, CommandSubmissionContext commands, string shaderFilePath, DecodedTextureData letters)
    {
        try
        {
            // b0 size of the picture in pixels, t0 the quads, t1 the letters.
            _rootSignature = Own(device.CreateRootSignature(new VersionedRootSignatureDescription(new RootSignatureDescription1(
                RootSignatureFlags.None,
                [
                    new(new RootConstants(0, 0, 2), ShaderVisibility.Vertex),
                    new(RootParameterType.ShaderResourceView, new RootDescriptor1(0, 0), ShaderVisibility.All),
                    new(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 1)), ShaderVisibility.Pixel)
                ],
                [
                    new StaticSamplerDescription(ShaderVisibility.Pixel, 0, 0)
                    {
                        Filter = Filter.MinMagMipLinear,
                        AddressU = TextureAddressMode.Clamp, AddressV = TextureAddressMode.Clamp, AddressW = TextureAddressMode.Clamp
                    }
                ]))));
            _pipelineState = Own(device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _rootSignature,
                VertexShader = ShaderCompiler.CompileFromFile(shaderFilePath, "VSOverlay", "vs_5_0"),
                PixelShader = ShaderCompiler.CompileFromFile(shaderFilePath, "PSOverlay", "ps_5_0"),
                // Premultiplied colour, like the effect sprites.
                BlendState = new BlendDescription(Blend.One, Blend.InverseSourceAlpha),
                RasterizerState = new RasterizerDescription(CullMode.None, FillMode.Solid),
                DepthStencilState = DepthStencilDescription.None,
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = [SolidGeometryPipeline.RenderTargetFormat],
                DepthStencilFormat = DepthStencilBuffer.DepthFormat,
                SampleDescription = new SampleDescription(MultisampledTarget.SampleCount, 0)
            }));

            _quads = Own(new FrameInstanceBufferRing(device, commands.FramesInFlight, MaxQuads));
            _heap = Own(new ShaderVisibleSrvHeap(device, 16));
            GpuTexture2D? texture = null;
            ID3D12Resource? staging = null;
            commands.ExecuteImmediateAndWait(list => (texture, staging) = GpuTexture2D.RecordUpload(device, list, letters));
            staging!.Dispose();
            int slot = _heap.AllocateBlock(1);
            Own(texture!).CreateShaderResourceView(device, _heap.GetCpuHandle(slot));
            _letters = _heap.GetGpuHandle(slot);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Draws the quads in their order into the bound target. Later passes have to bind their own state again.</summary>
    public void Draw(ID3D12GraphicsCommandList list, int slot, ArraySegment<OverlayQuad> quads, int width, int height)
    {
        _quads.WriteBatch(slot, 0, MemoryMarshal.Cast<OverlayQuad, Matrix4x4>(quads.AsSpan()));
        list.SetPipelineState(_pipelineState);
        list.SetGraphicsRootSignature(_rootSignature);
        list.SetDescriptorHeaps(_heap.Heap);
        list.SetGraphicsRoot32BitConstant(0, (uint)width, 0);
        list.SetGraphicsRoot32BitConstant(0, (uint)height, 1);
        list.SetGraphicsRootShaderResourceView(1, _quads.GetFrameGpuBaseAddress(slot));
        list.SetGraphicsRootDescriptorTable(2, _letters);
        list.DrawInstanced(6, (uint)quads.Count, 0, 0);
    }

    public void Dispose()
    {
        for (int i = _owned.Count - 1; i >= 0; i--)
        {
            _owned[i].Dispose();
        }

        _owned.Clear();
    }

    private T Own<T>(T resource) where T : IDisposable
    {
        _owned.Add(resource);
        return resource;
    }
}
