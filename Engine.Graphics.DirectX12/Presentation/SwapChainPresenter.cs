using Dustline.Engine.Graphics.DirectX12.Pipeline;
using Dustline.Engine.Graphics.DirectX12.Resources;
using Microsoft.Win32.SafeHandles;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Dustline.Engine.Graphics.DirectX12.Presentation;

/// <summary>
/// Manages the DXGI flip-model swap chain (<see cref="IDXGISwapChain3"/>), backbuffer resources,
/// render target views (RTVs), window resizing, and VSync / tearing presentation.
/// </summary>
public sealed class SwapChainPresenter : IDisposable
{
    private const int MaxWaitMilliseconds = 100;

    private readonly ID3D12Device _device;
    private readonly IDXGISwapChain3 _swapChain;
    private readonly DescriptorHeapAllocator _rtvHeap;
    private readonly ID3D12Resource?[] _backbuffers;
    private readonly SwapChainFlags _flags;
    private readonly FrameLatencyHandle _nextFrame;
    private readonly bool _supportsTearing;

    private int _width;
    private int _height;
    private bool _disposed;

    /// <summary>Creates a flip-model DXGI swap chain and associated RTV descriptor heap.</summary>
    public SwapChainPresenter(
        IDXGIFactory4 factory,
        ID3D12Device device,
        ID3D12CommandQueue commandQueue,
        nint windowHandle,
        int width,
        int height,
        int bufferCount,
        bool supportsTearing)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(commandQueue);

        if (windowHandle == nint.Zero)
        {
            throw new ArgumentException("Window handle must be non-zero.", nameof(windowHandle));
        }

        _device = device;
        _supportsTearing = supportsTearing;
        _width = Math.Max(1, width);
        _height = Math.Max(1, height);
        _backbuffers = new ID3D12Resource?[bufferCount];
        _rtvHeap = new DescriptorHeapAllocator(device, DescriptorHeapType.RenderTargetView, bufferCount);

        _flags = SwapChainFlags.FrameLatencyWaitableObject | (supportsTearing ? SwapChainFlags.AllowTearing : SwapChainFlags.None);
        var swapChainDesc = new SwapChainDescription1
        {
            Width = (uint)_width,
            Height = (uint)_height,
            Format = SolidGeometryPipeline.RenderTargetFormat,
            Stereo = false,
            SampleDescription = SampleDescription.Default,
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = (uint)bufferCount,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipDiscard,
            AlphaMode = AlphaMode.Ignore,
            Flags = _flags
        };

        using IDXGISwapChain1 swapChain1 = factory.CreateSwapChainForHwnd(commandQueue, windowHandle, swapChainDesc);
        // Disable automatic DXGI Alt+Enter exclusive fullscreen transitions so resizing stays explicit.
        factory.MakeWindowAssociation(windowHandle, WindowAssociationFlags.IgnoreAltEnter);

        _swapChain = swapChain1.QueryInterface<IDXGISwapChain3>();
        // Finished frames that queue up for the screen show old input. One is enough to keep the picture even.
        _swapChain.MaximumFrameLatency = 1;
        _nextFrame = new FrameLatencyHandle(_swapChain.FrameLatencyWaitableObject);
        WaitForNextFrame();
        CreateRenderTargetViews();
    }

    /// <summary>Current swap-chain width in pixels.</summary>
    public int Width => _width;

    /// <summary>Current swap-chain height in pixels.</summary>
    public int Height => _height;

    /// <summary>Index of the swap-chain backbuffer currently targeted for rendering.</summary>
    public int CurrentBackBufferIndex => (int)_swapChain.CurrentBackBufferIndex;

    /// <summary>Backbuffer texture resource for the active frame.</summary>
    public ID3D12Resource CurrentBackBuffer => _backbuffers[CurrentBackBufferIndex]!;

    /// <summary>RTV descriptor handle for the active frame's backbuffer.</summary>
    public CpuDescriptorHandle CurrentRtvHandle => _rtvHeap.GetCpuHandle(CurrentBackBufferIndex);

    /// <summary>
    /// Resizes the swap chain and recreates all RTVs. Caller must flush the GPU before calling.
    /// </summary>
    public void Resize(int width, int height)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (width < 1 || height < 1 || (_width == width && _height == height))
        {
            return;
        }

        // DXGI requires all outstanding references to swap-chain backbuffers to be released before ResizeBuffers.
        ReleaseBackbuffers();

        _swapChain.ResizeBuffers(
            (uint)_backbuffers.Length,
            (uint)width,
            (uint)height,
            SolidGeometryPipeline.RenderTargetFormat,
            _flags).CheckError();

        _width = width;
        _height = height;
        CreateRenderTargetViews();
    }

    /// <summary>Presents the completed backbuffer with VSync or unlocked tearing when supported.</summary>
    public void Present(bool verticalSync)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        uint syncInterval = verticalSync ? 1u : 0u;
        PresentFlags presentFlags = !verticalSync && _supportsTearing
            ? PresentFlags.AllowTearing
            : PresentFlags.None;

        _swapChain.Present(syncInterval, presentFlags);
    }

    /// <summary>
    /// Waits until the screen has taken the last frame. Call it once after every <see cref="Present"/> and read the
    /// input for the next frame afterwards, so that what is shown is as fresh as possible.
    /// </summary>
    public void WaitForNextFrame()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        // The limit keeps the program alive if the driver never answers.
        _nextFrame.WaitOne(MaxWaitMilliseconds);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        ReleaseBackbuffers();
        _nextFrame.Dispose();
        _swapChain.Dispose();
        _rtvHeap.Dispose();
    }

    private sealed class FrameLatencyHandle : WaitHandle
    {
        public FrameLatencyHandle(nint handle) => SafeWaitHandle = new SafeWaitHandle(handle, ownsHandle: true);
    }

    private void CreateRenderTargetViews()
    {
        for (int i = 0; i < _backbuffers.Length; i++)
        {
            ID3D12Resource backbuffer = _swapChain.GetBuffer<ID3D12Resource>((uint)i);
            _backbuffers[i] = backbuffer;
            _device.CreateRenderTargetView(backbuffer, null, _rtvHeap.GetCpuHandle(i));
        }
    }

    private void ReleaseBackbuffers()
    {
        for (int i = 0; i < _backbuffers.Length; i++)
        {
            _backbuffers[i]?.Dispose();
            _backbuffers[i] = null;
        }
    }
}
