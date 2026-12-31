using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Dustline.Engine.Graphics.DirectX12.Resources;

/// <summary>
/// Manages the 32-bit floating-point depth buffer (<c>D32_Float</c>) and its DSV descriptor heap.
/// </summary>
public sealed class DepthStencilBuffer : IDisposable
{
    /// <summary>Depth format matching the solid geometry PSO.</summary>
    public const Format DepthFormat = Format.D32_Float;

    private readonly ID3D12Device _device;
    private readonly DescriptorHeapAllocator _dsvHeap;
    private readonly int _sampleCount;
    private ID3D12Resource? _depthTexture;
    private int _width;
    private int _height;
    private bool _disposed;

    /// <summary>Initializes a depth-stencil buffer manager and allocates its DSV descriptor heap.</summary>
    /// <param name="device">The device.</param>
    /// <param name="sampleCount">Samples per pixel, the same as in the colour target it is used with.</param>
    public DepthStencilBuffer(ID3D12Device device, int sampleCount = 1)
    {
        _sampleCount = sampleCount;
        _device = device ?? throw new ArgumentNullException(nameof(device));
        _dsvHeap = new DescriptorHeapAllocator(device, DescriptorHeapType.DepthStencilView, 1);
    }

    /// <summary>DSV descriptor handle for binding the depth buffer to Output Merger.</summary>
    public CpuDescriptorHandle DsvHandle => _dsvHeap.GetCpuHandle(0);

    /// <summary>Indicates whether a depth texture is currently allocated for a non-zero viewport.</summary>
    public bool IsAllocated => _depthTexture is not null;

    /// <summary>
    /// Recreates the depth buffer to match <paramref name="width"/> by <paramref name="height"/>.
    /// Caller must ensure the GPU is idle before resizing.
    /// </summary>
    public void Resize(int width, int height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (width < 1 || height < 1)
        {
            ReleaseTexture();
            return;
        }

        if (_depthTexture is not null && _width == width && _height == height)
        {
            return;
        }

        ReleaseTexture();

        var resourceDesc = ResourceDescription.Texture2D(
            Format.R32_Typeless,
            (uint)width,
            (uint)height,
            arraySize: 1,
            mipLevels: 1,
            sampleCount: (uint)_sampleCount,
            sampleQuality: 0,
            flags: ResourceFlags.AllowDepthStencil);

        // Specifying an optimized clear value matching ClearDepthStencilView (1.0f) lets the GPU
        // use fast hierarchical-Z clears on GTX 1650 hardware.
        var optimizedClearValue = new ClearValue(DepthFormat, new DepthStencilValue(1.0f, 0));

        _depthTexture = _device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            resourceDesc,
            ResourceStates.DepthWrite,
            optimizedClearValue);

        _device.CreateDepthStencilView(
            _depthTexture,
            new DepthStencilViewDescription
            {
                Format = DepthFormat,
                ViewDimension = _sampleCount > 1 ? DepthStencilViewDimension.Texture2DMultisampled : DepthStencilViewDimension.Texture2D
            },
            DsvHandle);

        _width = width;
        _height = height;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ReleaseTexture();
        _dsvHeap.Dispose();
    }

    internal ID3D12Resource Texture => _depthTexture ?? throw new InvalidOperationException("Depth buffer is not allocated.");

    internal void CreateShaderView(CpuDescriptorHandle handle)
    {
        _device.CreateShaderResourceView(Texture, new ShaderResourceViewDescription
        {
            Format = Format.R32_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, handle);
    }

    private void ReleaseTexture()
    {
        _depthTexture?.Dispose();
        _depthTexture = null;
        _width = 0;
        _height = 0;
    }
}
