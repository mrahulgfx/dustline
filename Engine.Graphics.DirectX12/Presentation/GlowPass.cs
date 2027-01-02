using Dustline.Engine.Graphics.DirectX12.Pipeline;
using Dustline.Engine.Graphics.DirectX12.Resources;
using Dustline.Engine.Graphics.DirectX12.Textures;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Dustline.Engine.Graphics.DirectX12.Presentation;

/// <summary>Lets lamps, flashes and fire shine beyond their edges. Drawn before the HUD, whose white letters must not glow.</summary>
public sealed class GlowPass : IDisposable
{
    private const int Smaller = 4;
    private const float Strength = 0.55f;
    private const Format PictureFormat = SolidGeometryPipeline.RenderTargetFormat;

    private readonly List<IDisposable> _owned = [];
    private readonly ID3D12Device _device;
    private readonly ID3D12RootSignature _rootSignature;
    private readonly ID3D12PipelineState _bright;
    private readonly ID3D12PipelineState _blur;
    private readonly ID3D12PipelineState _add;
    private readonly ShaderVisibleSrvHeap _heap;
    private readonly DescriptorHeapAllocator _targets;
    private readonly int _firstSlot;
    // The whole picture with one sample, then two small ones that take turns.
    private readonly ID3D12Resource?[] _pictures = new ID3D12Resource?[3];
    private int _width;
    private int _height;

    /// <summary>Compiles the shaders. <see cref="Resize"/> has to follow.</summary>
    public GlowPass(ID3D12Device device)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _rootSignature = Own(device.CreateRootSignature(new VersionedRootSignatureDescription(new RootSignatureDescription1(RootSignatureFlags.None,
            [
                new(new RootConstants(0, 0, 4), ShaderVisibility.Pixel),
                new(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 0)), ShaderVisibility.Pixel)
            ],
            [
                new StaticSamplerDescription(ShaderVisibility.Pixel, 0, 0)
                {
                    Filter = Filter.MinMagMipLinear, AddressU = TextureAddressMode.Clamp, AddressV = TextureAddressMode.Clamp, AddressW = TextureAddressMode.Clamp
                }
            ]))));
        string shader = Path.Combine(AppContext.BaseDirectory, "Shaders", "Glow", "Glow.hlsl");
        ID3D12PipelineState Pipeline(string entry, BlendDescription blend, int samples) => Own(device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
        {
            RootSignature = _rootSignature,
            VertexShader = ShaderCompiler.CompileFromFile(shader, "VSGlow", "vs_5_0"),
            PixelShader = ShaderCompiler.CompileFromFile(shader, entry, "ps_5_0"),
            BlendState = blend,
            RasterizerState = new RasterizerDescription(CullMode.None, FillMode.Solid),
            DepthStencilState = DepthStencilDescription.None,
            SampleMask = uint.MaxValue,
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RenderTargetFormats = [PictureFormat],
            SampleDescription = new SampleDescription((uint)samples, 0)
        }));
        _bright = Pipeline("PSBright", BlendDescription.Opaque, 1);
        _blur = Pipeline("PSBlur", BlendDescription.Opaque, 1);
        _add = Pipeline("PSAdd", new BlendDescription(Blend.One, Blend.One), MultisampledTarget.SampleCount);
        _heap = Own(new ShaderVisibleSrvHeap(device, 16));
        _firstSlot = _heap.AllocateBlock(_pictures.Length);
        _targets = Own(new DescriptorHeapAllocator(device, DescriptorHeapType.RenderTargetView, _pictures.Length));
    }

    /// <summary>Makes the pictures for a new size. The graphics card must be idle.</summary>
    public void Resize(int width, int height)
    {
        (_width, _height) = (width, height);
        for (int i = 0; i < _pictures.Length; i++)
        {
            _pictures[i]?.Dispose();
            (int across, int down) = SizeOf(i);
            _pictures[i] = _device.CreateCommittedResource(new HeapProperties(HeapType.Default), HeapFlags.None,
                ResourceDescription.Texture2D(PictureFormat, (uint)across, (uint)down, arraySize: 1, mipLevels: 1, flags: ResourceFlags.AllowRenderTarget),
                ResourceStates.PixelShaderResource, new ClearValue(PictureFormat, new Color4(0f, 0f, 0f, 1f)));
            _device.CreateShaderResourceView(_pictures[i], null, _heap.GetCpuHandle(_firstSlot + i));
            _device.CreateRenderTargetView(_pictures[i], null, _targets.GetCpuHandle(i));
        }
    }

    /// <summary>Adds the glow to the picture drawn so far. Leaves its target bound without depth.</summary>
    public void Draw(ID3D12GraphicsCommandList list, MultisampledTarget scene)
    {
        scene.ResolveTo(list, _pictures[0]!, ResourceStates.PixelShaderResource, ResourceStates.PixelShaderResource);
        list.SetGraphicsRootSignature(_rootSignature);
        list.SetDescriptorHeaps(_heap.Heap);
        (int across, int down) = SizeOf(1);
        Fill(list, _bright, from: 0, to: 1, 1f / _width, 1f / _height);
        Fill(list, _blur, from: 1, to: 2, 1f / across, 0f);
        Fill(list, _blur, from: 2, to: 1, 0f, 1f / down);
        list.OMSetRenderTargets(scene.RtvHandle, null);
        Triangle(list, _add, from: 1, _width, _height, 0f, 0f);
    }

    private void Fill(ID3D12GraphicsCommandList list, ID3D12PipelineState pipeline, int from, int to, float x, float y)
    {
        list.ResourceBarrierTransition(_pictures[to]!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
        list.OMSetRenderTargets(_targets.GetCpuHandle(to), null);
        (int across, int down) = SizeOf(to);
        Triangle(list, pipeline, from, across, down, x, y);
        list.ResourceBarrierTransition(_pictures[to]!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
    }

    private void Triangle(ID3D12GraphicsCommandList list, ID3D12PipelineState pipeline, int from, int width, int height, float x, float y)
    {
        list.RSSetViewport(new Viewport(0, 0, width, height, 0f, 1f));
        list.RSSetScissorRect(new Vortice.RawRect(0, 0, width, height));
        list.SetPipelineState(pipeline);
        list.SetGraphicsRoot32BitConstant(0, BitConverter.SingleToUInt32Bits(x), 0);
        list.SetGraphicsRoot32BitConstant(0, BitConverter.SingleToUInt32Bits(y), 1);
        list.SetGraphicsRoot32BitConstant(0, BitConverter.SingleToUInt32Bits(Strength), 2);
        list.SetGraphicsRootDescriptorTable(1, _heap.GetGpuHandle(_firstSlot + from));
        list.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        list.DrawInstanced(3, 1, 0, 0);
    }

    private (int Width, int Height) SizeOf(int picture) => picture == 0 ? (_width, _height) : (Math.Max(1, _width / Smaller), Math.Max(1, _height / Smaller));

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (ID3D12Resource? picture in _pictures)
        {
            picture?.Dispose();
        }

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
