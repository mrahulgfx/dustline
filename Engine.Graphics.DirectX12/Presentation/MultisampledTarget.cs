using Dustline.Engine.Graphics.DirectX12.Pipeline;
using Dustline.Engine.Graphics.DirectX12.Resources;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;

namespace Dustline.Engine.Graphics.DirectX12.Presentation;

/// <summary>
/// The picture while it is being drawn, with several samples for every pixel, so that edges come out smooth. Shaders
/// already write display values, so averaging the samples gives what the eye expects.
/// </summary>
public sealed class MultisampledTarget : IDisposable
{
    /// <summary>Samples per pixel. Every DirectX 12 card has to support four for this format.</summary>
    public const int SampleCount = 4;

    private readonly ID3D12Device _device;
    private readonly DescriptorHeapAllocator _rtvHeap;
    private ID3D12Resource? _color;

    /// <summary>Prepares the target. It has no memory before the first <see cref="Resize"/>.</summary>
    public MultisampledTarget(ID3D12Device device)
    {
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _rtvHeap = new DescriptorHeapAllocator(device, DescriptorHeapType.RenderTargetView, 1);
    }

    /// <summary>Descriptor to draw into.</summary>
    public CpuDescriptorHandle RtvHandle => _rtvHeap.GetCpuHandle(0);

    /// <summary>Makes it as large as the swap chain. The GPU must be idle.</summary>
    /// <param name="width">Width in pixels.</param>
    /// <param name="height">Height in pixels.</param>
    /// <param name="clearColor">What it is usually cleared to, which makes clearing fast.</param>
    public void Resize(int width, int height, Color4 clearColor)
    {
        _color?.Dispose();
        _color = _device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(SolidGeometryPipeline.RenderTargetFormat, (uint)width, (uint)height, arraySize: 1, mipLevels: 1,
                sampleCount: SampleCount, sampleQuality: 0, flags: ResourceFlags.AllowRenderTarget),
            ResourceStates.RenderTarget,
            new ClearValue(SolidGeometryPipeline.RenderTargetFormat, clearColor));
        _device.CreateRenderTargetView(_color, null, RtvHandle);
    }

    /// <summary>Averages the samples into the backbuffer, which goes from Present to <paramref name="after"/>.</summary>
    public void ResolveTo(ID3D12GraphicsCommandList list, ID3D12Resource backbuffer, ResourceStates after, ResourceStates before = ResourceStates.Present)
    {
        ID3D12Resource color = _color ?? throw new InvalidOperationException("The target has no size yet.");
        list.ResourceBarrierTransition(color, ResourceStates.RenderTarget, ResourceStates.ResolveSource);
        list.ResourceBarrierTransition(backbuffer, before, ResourceStates.ResolveDest);
        list.ResolveSubresource(backbuffer, 0, color, 0, SolidGeometryPipeline.RenderTargetFormat);
        list.ResourceBarrierTransition(backbuffer, ResourceStates.ResolveDest, after);
        list.ResourceBarrierTransition(color, ResourceStates.ResolveSource, ResourceStates.RenderTarget);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _color?.Dispose();
        _color = null;
        _rtvHeap.Dispose();
    }
}
