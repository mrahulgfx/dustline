using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Commands;

/// <summary>
/// Manages the DirectX 12 graphics command queue, per-frame command allocators, reusable graphics
/// command list, and GPU fence synchronization for overlapped frames-in-flight.
/// </summary>
public sealed class CommandSubmissionContext : IDisposable
{
    private readonly ID3D12CommandQueue _commandQueue;
    private readonly ID3D12CommandAllocator[] _commandAllocators;
    private readonly ID3D12GraphicsCommandList _commandList;
    private readonly ID3D12Fence _fence;
    private readonly AutoResetEvent _fenceEvent;
    private readonly ulong[] _frameFenceValues;

    private ulong _nextFenceValue = 1;
    private bool _disposed;

    /// <summary>
    /// Creates a command submission context supporting <paramref name="framesInFlight"/> buffered frames.
    /// </summary>
    public CommandSubmissionContext(ID3D12Device device, int framesInFlight = 2)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (framesInFlight is < 2 or > 3)
        {
            throw new ArgumentOutOfRangeException(nameof(framesInFlight), framesInFlight, "Frames in flight must be 2 or 3.");
        }

        FramesInFlight = framesInFlight;
        _frameFenceValues = new ulong[framesInFlight];
        _commandAllocators = new ID3D12CommandAllocator[framesInFlight];

        _commandQueue = device.CreateCommandQueue(new CommandQueueDescription(CommandListType.Direct));

        for (int i = 0; i < framesInFlight; i++)
        {
            _commandAllocators[i] = device.CreateCommandAllocator(CommandListType.Direct);
        }

        _commandList = device.CreateCommandList<ID3D12GraphicsCommandList>(
            0,
            CommandListType.Direct,
            _commandAllocators[0],
            initialState: null);
        // Command lists are created in the recording state; close immediately until the first BeginFrame.
        _commandList.Close();

        _fence = device.CreateFence(0);
        _fenceEvent = new AutoResetEvent(false);
    }

    /// <summary>Number of frames buffered concurrently between CPU and GPU.</summary>
    public int FramesInFlight { get; }

    /// <summary>Primary Direct3D 12 graphics command queue.</summary>
    public ID3D12CommandQueue CommandQueue => _commandQueue;

    /// <summary>Reusable graphics command list for recording draw and copy commands.</summary>
    public ID3D12GraphicsCommandList CommandList => _commandList;

    /// <summary>
    /// Waits only if the GPU is still executing the previous frame recorded into <paramref name="frameSlot"/>,
    /// then resets that slot's command allocator and opens the command list for recording.
    /// </summary>
    public ID3D12GraphicsCommandList BeginFrame(int frameSlot, ID3D12PipelineState? initialPipelineState = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Wait on this slot's fence only when the GPU has not yet retired the older commands in this allocator.
        WaitForFenceValue(_frameFenceValues[frameSlot]);

        ID3D12CommandAllocator allocator = _commandAllocators[frameSlot];
        allocator.Reset();
        _commandList.Reset(allocator, initialPipelineState);
        return _commandList;
    }

    /// <summary>
    /// Closes and submits the active command list and schedules a GPU fence signal for <paramref name="frameSlot"/>.
    /// </summary>
    public void SubmitFrame(int frameSlot)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _commandList.Close();
        _commandQueue.ExecuteCommandList(_commandList);

        ulong fenceValue = _nextFenceValue++;
        _commandQueue.Signal(_fence, fenceValue);
        _frameFenceValues[frameSlot] = fenceValue;
    }

    /// <summary>
    /// Records and executes a one-shot command batch (such as static GPU mesh upload) and waits until complete.
    /// </summary>
    public void ExecuteImmediateAndWait(Action<ID3D12GraphicsCommandList> recordCommands)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(recordCommands);

        WaitForGpuIdle();

        ID3D12CommandAllocator allocator = _commandAllocators[0];
        allocator.Reset();
        _commandList.Reset(allocator, initialState: null);

        recordCommands(_commandList);

        _commandList.Close();
        _commandQueue.ExecuteCommandList(_commandList);
        WaitForGpuIdle();
    }

    /// <summary>
    /// Blocks until the GPU has finished executing all previously submitted work on the graphics queue.
    /// Must be called before resizing swap-chain buffers or releasing GPU resources.
    /// </summary>
    public void WaitForGpuIdle()
    {
        if (_disposed)
        {
            return;
        }

        ulong fenceValue = _nextFenceValue++;
        _commandQueue.Signal(_fence, fenceValue);
        WaitForFenceValue(fenceValue);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        WaitForGpuIdle();
        _disposed = true;

        _fenceEvent.Dispose();
        _fence.Dispose();
        _commandList.Dispose();

        for (int i = 0; i < _commandAllocators.Length; i++)
        {
            _commandAllocators[i].Dispose();
        }

        _commandQueue.Dispose();
    }

    private void WaitForFenceValue(ulong fenceValue)
    {
        if (fenceValue == 0 || _fence.CompletedValue >= fenceValue)
        {
            return;
        }

        _fence.SetEventOnCompletion(fenceValue, _fenceEvent);
        _fenceEvent.WaitOne();
    }
}
