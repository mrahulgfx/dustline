using System.Diagnostics;
using System.Numerics;
using Dustline.Engine.Graphics.Abstractions;
using Dustline.Engine.Graphics.DirectX12.Commands;
using Dustline.Engine.Graphics.DirectX12.Device;
using Dustline.Engine.Graphics.DirectX12.Diagnostics;
using Dustline.Engine.Graphics.DirectX12.Overlay;
using Dustline.Engine.Graphics.DirectX12.Pipeline;
using Dustline.Engine.Graphics.DirectX12.Presentation;
using Dustline.Engine.Graphics.DirectX12.Resources;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Resources.Textures;
using Dustline.Engine.Scene;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.Mathematics;

namespace Dustline.Engine.Graphics.DirectX12;

/// <summary>
/// Hardware-accelerated DirectX 12 implementation of <see cref="IRenderer"/> coordinating device,
/// command queues/fences, swap chain, depth buffer, HLSL pipeline, static GPU mesh, and telemetry.
/// </summary>
public sealed class DirectX12SceneRenderer : IRenderer
{
    private const int FramesInFlight = 2;
    private const float ViewModelNearMeters = 0.012f;
    private const float ViewModelFarMeters = 10f;

    // Desert sky color matching the Phase 1 Outpost 07 atmosphere.
    private static readonly Color4 DefaultClearColor = new(132f / 255f, 155f / 255f, 168f / 255f, 1f);

    private readonly DirectX12DeviceContext _deviceContext;
    private readonly CommandSubmissionContext _commands;
    private readonly SwapChainPresenter _swapChain;
    private readonly DepthStencilBuffer _depthBuffer;
    private readonly MultisampledTarget _sceneTarget;
    private readonly GlowPass _glow;
    private readonly SolidGeometryPipeline _pipeline;
    private readonly FrameConstantBufferRing _constantBufferRing;
    private readonly GpuTimestampProfiler _gpuProfiler;
    private readonly FrameMetricsTracker _metricsTracker;
    private readonly Stopwatch _frameIntervalClock = Stopwatch.StartNew();
    private readonly Stopwatch _cpuFrameClock = new();
    private readonly Stopwatch _windClock = Stopwatch.StartNew();

    private TexturedScene? _scene;
    private TexturedScene? _preparedScene;
    private GpuMeshBuffer? _activeMesh;
    private OverlayRenderer? _overlay;
    private int _viewportWidth;
    private int _viewportHeight;
    private bool _isMinimized;
    private bool _disposed;

    /// <summary>
    /// Creates a DirectX 12 renderer bound to a Windows <c>HWND</c>.
    /// </summary>
    public DirectX12SceneRenderer(
        nint windowHandle,
        int width,
        int height,
        string shaderFilePath,
        bool verticalSync = true,
        bool requestDebugLayer = false)
    {
        VerticalSync = verticalSync;
        ClearColor = DefaultClearColor;
        WorldTransform = Matrix4x4.Identity;

        _deviceContext = new DirectX12DeviceContext(requestDebugLayer);
        try
        {
            _commands = new CommandSubmissionContext(_deviceContext.Device, FramesInFlight);
            _swapChain = new SwapChainPresenter(
                _deviceContext.Factory,
                _deviceContext.Device,
                _commands.CommandQueue,
                windowHandle,
                width,
                height,
                FramesInFlight,
                _deviceContext.Capabilities.SupportsTearing);
            _depthBuffer = new DepthStencilBuffer(_deviceContext.Device, MultisampledTarget.SampleCount);
            _sceneTarget = new MultisampledTarget(_deviceContext.Device);
            _glow = new GlowPass(_deviceContext.Device);
            _pipeline = new SolidGeometryPipeline(_deviceContext.Device, shaderFilePath);
            _constantBufferRing = new FrameConstantBufferRing(_deviceContext.Device, FramesInFlight);
            _gpuProfiler = new GpuTimestampProfiler(_deviceContext.Device, _commands.CommandQueue, FramesInFlight);
            _metricsTracker = new FrameMetricsTracker();

            _viewportWidth = _swapChain.Width;
            _viewportHeight = _swapChain.Height;
            _depthBuffer.Resize(_viewportWidth, _viewportHeight);
            _sceneTarget.Resize(_viewportWidth, _viewportHeight, ClearColor);
            _glow.Resize(_viewportWidth, _viewportHeight);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Probed DirectX 12 adapter and feature capabilities.</summary>
    public GraphicsCapabilities Capabilities => _deviceContext.Capabilities;

    /// <summary>Rolling frame performance tracker.</summary>
    public FrameMetricsTracker Metrics => _metricsTracker;

    /// <summary>Controls swap-chain vertical synchronization.</summary>
    public bool VerticalSync { get; set; }

    /// <summary>Background clear color used before drawing scene geometry.</summary>
    public Color4 ClearColor { get; set; }

    /// <summary>World transformation matrix applied to the active mesh.</summary>
    public Matrix4x4 WorldTransform { get; set; }

    /// <summary>
    /// Uploads a new static mesh to GPU-local VRAM, replacing any previously loaded mesh after
    /// waiting for in-flight frames to finish referencing the old buffers. Pass <c>null</c> to render
    /// clear-screen only (Milestone A).
    /// </summary>
    public void LoadMesh(IndexedMeshData? mesh)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Ensure the GPU is no longer reading the previous vertex/index buffers before releasing them.
        _commands.WaitForGpuIdle();
        _scene?.Dispose();
        _scene = null;
        _activeMesh?.Dispose();
        _activeMesh = mesh is not null
            ? GpuMeshBuffer.Upload(_deviceContext.Device, _commands, mesh)
            : null;
    }

    /// <inheritdoc />
    public void Resize(int viewportWidth, int viewportHeight)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (viewportWidth < 2 || viewportHeight < 2)
        {
            _isMinimized = true;
            return;
        }

        _isMinimized = false;
        if (_viewportWidth == viewportWidth && _viewportHeight == viewportHeight)
        {
            return;
        }

        // Flush all in-flight GPU work before releasing swap-chain backbuffers and recreating depth memory.
        _commands.WaitForGpuIdle();
        _swapChain.Resize(viewportWidth, viewportHeight);
        _depthBuffer.Resize(viewportWidth, viewportHeight);
        _sceneTarget.Resize(viewportWidth, viewportHeight, ClearColor);
        _glow.Resize(viewportWidth, viewportHeight);

        _viewportWidth = viewportWidth;
        _viewportHeight = viewportHeight;
    }

    /// <inheritdoc />
    public void Render(in RenderFrameState frame)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RenderInternal(frame, capturePixels: false, out _);
    }

    /// <summary>
    /// Uploads static models once, replacing the diagnostic mesh, and the models that
    /// <see cref="DynamicModel.ModelIndex"/> refers to.
    /// </summary>
    public void LoadScene(string shader, string assetsRoot, IEnumerable<ModelInstances> models,
        LevelEnvironment? environment = null, IReadOnlyList<LoadedModelAsset>? movingModels = null)
    {
        LoadMesh(null);
        PrepareScene(shader, assetsRoot, models, environment, movingModels);
        ShowPreparedScene();
    }

    /// <summary>Uploads a scene beside the one on show, which can be drawn meanwhile. May run on another thread.</summary>
    public void PrepareScene(string shader, string assetsRoot, IEnumerable<ModelInstances> models,
        LevelEnvironment? environment = null, IReadOnlyList<LoadedModelAsset>? movingModels = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        // A queue of its own: the frames' lists and fences belong to the thread that draws.
        using var commands = new CommandSubmissionContext(_deviceContext.Device, _commands.FramesInFlight);
        var scene = new TexturedScene(_deviceContext.Device, commands, shader, assetsRoot, models,
            environment ?? new LevelEnvironment(), movingModels ?? []);
        Interlocked.Exchange(ref _preparedScene, scene)?.Dispose();
    }

    /// <summary>Puts what <see cref="PrepareScene"/> has uploaded in place of what was shown.</summary>
    public void ShowPreparedScene()
    {
        TexturedScene scene = Interlocked.Exchange(ref _preparedScene, null) ?? throw new InvalidOperationException("No scene is prepared.");
        LoadMesh(null);
        _scene = scene;
    }

    /// <summary>Prepares what <see cref="RenderFrameState.Overlay"/> needs. Without it no overlay is drawn.</summary>
    /// <param name="shader">Path of <c>Overlay.hlsl</c>.</param>
    /// <param name="letters">The font's picture, with the letters in its alpha.</param>
    public void LoadOverlay(string shader, DecodedTextureData letters)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _commands.WaitForGpuIdle();
        _overlay?.Dispose();
        _overlay = null;
        _overlay = new OverlayRenderer(_deviceContext.Device, _commands, shader, letters);
    }

    /// <summary>
    /// Renders one frame and reads back the exact hardware-rendered backbuffer pixels for visual validation.
    /// </summary>
    public CapturedFrameData RenderAndCapture(in RenderFrameState frame)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RenderInternal(frame, capturePixels: true, out CapturedFrameData? captured);
        return captured ?? throw new InvalidOperationException("Cannot capture frame while viewport is minimized.");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _commands?.WaitForGpuIdle();
        _overlay?.Dispose();
        _scene?.Dispose();
        _scene = null;
        _preparedScene?.Dispose();
        _activeMesh?.Dispose();
        _gpuProfiler?.Dispose();
        _constantBufferRing?.Dispose();
        _pipeline?.Dispose();
        _glow?.Dispose();
        _sceneTarget?.Dispose();
        _depthBuffer?.Dispose();
        _swapChain?.Dispose();
        _commands?.Dispose();
        _deviceContext?.Dispose();
    }

    private void RenderInternal(in RenderFrameState frame, bool capturePixels, out CapturedFrameData? captured)
    {
        captured = null;
        if (_isMinimized || _viewportWidth < 2 || _viewportHeight < 2 || !_depthBuffer.IsAllocated)
        {
            return;
        }

        double frameIntervalMs = _frameIntervalClock.Elapsed.TotalMilliseconds;
        _frameIntervalClock.Restart();

        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        _cpuFrameClock.Restart();

        int frameSlot = _swapChain.CurrentBackBufferIndex;
        ID3D12GraphicsCommandList commandList = _commands.BeginFrame(frameSlot, _pipeline.PipelineState);

        // Read back the GPU timestamp completed during the previous cycle of this frame slot.
        double? gpuFrameMs = _gpuProfiler.ReadCompletedFrameMilliseconds(frameSlot);
        _gpuProfiler.BeginFrame(commandList, frameSlot);

        ID3D12Resource backbuffer = _swapChain.CurrentBackBuffer;
        CpuDescriptorHandle rtvHandle = _sceneTarget.RtvHandle;
        CpuDescriptorHandle dsvHandle = _depthBuffer.DsvHandle;

        DynamicModel[] moving = frame.DynamicModels ?? [];
        commandList.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _scene?.PrepareMovingModels(commandList, frameSlot, moving, frame.Camera.WorldPosition);

        commandList.OMSetRenderTargets(rtvHandle, dsvHandle);
        commandList.ClearRenderTargetView(rtvHandle, ClearColor);
        commandList.ClearDepthStencilView(dsvHandle, ClearFlags.Depth, 1.0f, 0);

        commandList.RSSetViewport(new Viewport(0, 0, _viewportWidth, _viewportHeight, 0.0f, 1.0f));
        commandList.RSSetScissorRect(new Vortice.RawRect(0, 0, _viewportWidth, _viewportHeight));

        int drawCalls = 0;
        int triangles = 0;

        if (_scene is not null || _activeMesh is not null)
        {
            float aspectRatio = (float)_viewportWidth / _viewportHeight;
            SceneFrameConstants constants = SceneFrameConstants.Create(WorldTransform, frame.Camera, aspectRatio,
                _scene?.Environment, (float)_windClock.Elapsed.TotalSeconds);
            if (frame.IsHazeless)
            {
                constants = constants with { CameraWorldPositionAndMaxFog = constants.CameraWorldPositionAndMaxFog with { W = 0f } };
            }

            ulong cbvAddress = _constantBufferRing.WriteFrame(frameSlot, constants);

            if (_scene is not null)
            {
                _scene.Draw(commandList, frameSlot, cbvAddress, constants.ViewProjection,
                    frame.Camera.WorldPosition, moving, out drawCalls, out triangles);
                float fieldOfView = frame.ViewModelFieldOfViewRadians > 0f
                    ? frame.ViewModelFieldOfViewRadians
                    : frame.Camera.ComputeVerticalFieldOfViewRadians(aspectRatio);
                SceneFrameConstants own = constants with
                {
                    // Snow does not settle on what is in the player's hands.
                    FogColorAndDistance = constants.FogColorAndDistance with { Y = 0f },
                    ViewProjection = frame.Camera.CreateViewMatrix()
                        * Matrix4x4.CreatePerspectiveFieldOfView(fieldOfView, aspectRatio, ViewModelNearMeters, ViewModelFarMeters)
                };
                _scene.DrawViewModels(commandList, frameSlot, own, moving,
                    new Viewport(0, 0, _viewportWidth, _viewportHeight, 0f, 1f), ref drawCalls, ref triangles);
                _scene.DrawSprites(commandList, frameSlot, cbvAddress, frame.Sprites, ref drawCalls);
            }
            else if (_activeMesh is not null)
            {
                commandList.SetGraphicsRootSignature(_pipeline.RootSignature);
                commandList.SetGraphicsRootConstantBufferView(0, cbvAddress);
                commandList.IASetVertexBuffers(0, _activeMesh.VertexBufferView);
                commandList.IASetIndexBuffer(_activeMesh.IndexBufferView);
                commandList.DrawIndexedInstanced((uint)_activeMesh.IndexCount, 1, 0, 0, 0);
                drawCalls = 1;
                triangles = _activeMesh.TriangleCount;
            }
        }

        if (_scene is not null && !frame.IsHazeless)
        {
            _glow.Draw(commandList, _sceneTarget);
            commandList.OMSetRenderTargets(rtvHandle, dsvHandle);
        }

        if (_overlay is not null && frame.Overlay.Count > 0)
        {
            _overlay.Draw(commandList, frameSlot, frame.Overlay, _viewportWidth, _viewportHeight);
            drawCalls++;
        }

        ID3D12Resource? readbackBuffer = null;
        uint readbackPitch = 0;

        if (capturePixels)
        {
            // Resolve -> COPY_SOURCE -> readback -> PRESENT only during explicit captures.
            _sceneTarget.ResolveTo(commandList, backbuffer, ResourceStates.CopySource);
            (readbackBuffer, readbackPitch) = BackbufferReadback.RecordCopy(
                _deviceContext.Device,
                commandList,
                backbuffer,
                _viewportWidth,
                _viewportHeight);
            commandList.ResourceBarrierTransition(backbuffer, ResourceStates.CopySource, ResourceStates.Present);
        }
        else
        {
            _sceneTarget.ResolveTo(commandList, backbuffer, ResourceStates.Present);
        }

        _gpuProfiler.EndFrame(commandList, frameSlot);
        _commands.SubmitFrame(frameSlot);

        if (capturePixels && readbackBuffer is not null)
        {
            using (readbackBuffer)
            {
                _commands.WaitForGpuIdle();
                captured = BackbufferReadback.ExtractPixels(readbackBuffer, _viewportWidth, _viewportHeight, readbackPitch);
            }
        }

        _swapChain.Present(VerticalSync);

        _cpuFrameClock.Stop();
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

        var statistics = new RenderStatistics(
            CpuFrameTimeMilliseconds: _cpuFrameClock.Elapsed.TotalMilliseconds,
            GpuFrameTimeMilliseconds: gpuFrameMs,
            DrawCallCount: drawCalls,
            TriangleCount: triangles,
            ManagedBytesAllocated: allocatedBytes,
            DedicatedVideoMemoryUsageBytes: _deviceContext.QueryDedicatedVideoMemoryUsageBytes());

        _metricsTracker.RecordFrame(frameIntervalMs, statistics);
        if (VerticalSync)
        {
            // Without it nothing queues up, and waiting would only cost frames.
            _swapChain.WaitForNextFrame();
        }
    }
}
