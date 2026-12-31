using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Diagnostics;

/// <summary>
/// Measures real GPU frame execution time in milliseconds using DirectX 12 timestamp queries.
/// Returns <c>null</c> until a frame slot has completed or if timestamp queries are unsupported.
/// </summary>
public sealed unsafe class GpuTimestampProfiler : IDisposable
{
    private readonly ID3D12QueryHeap? _queryHeap;
    private readonly ID3D12Resource? _readbackBuffer;
    private readonly ulong* _mappedTimestamps;
    private readonly double _ticksToMilliseconds;
    private readonly bool[] _slotRecorded;
    private bool _disposed;

    /// <summary>Initializes GPU timestamp query resources if supported by <paramref name="commandQueue"/>.</summary>
    public GpuTimestampProfiler(ID3D12Device device, ID3D12CommandQueue commandQueue, int framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(commandQueue);

        _slotRecorded = new bool[framesInFlight];

        if (commandQueue.GetTimestampFrequency(out ulong frequency).Failure || frequency == 0)
        {
            return;
        }

        _ticksToMilliseconds = 1000.0 / frequency;
        uint queryCount = (uint)(framesInFlight * 2);

        _queryHeap = device.CreateQueryHeap<ID3D12QueryHeap>(new QueryHeapDescription(QueryHeapType.Timestamp, queryCount));
        _readbackBuffer = device.CreateCommittedResource(
            new HeapProperties(HeapType.Readback),
            HeapFlags.None,
            ResourceDescription.Buffer(queryCount * sizeof(ulong)),
            ResourceStates.CopyDest);

        void* mapped = null;
        _readbackBuffer.Map(0, &mapped);
        _mappedTimestamps = (ulong*)mapped;
    }

    /// <summary><c>true</c> when GPU timestamp queries are supported and active.</summary>
    public bool IsSupported => _queryHeap is not null;

    /// <summary>
    /// Reads the completed GPU duration for <paramref name="frameSlot"/> after its fence has retired,
    /// or returns <c>null</c> if no completed measurement exists yet.
    /// </summary>
    public double? ReadCompletedFrameMilliseconds(int frameSlot)
    {
        if (_disposed || _queryHeap is null || !_slotRecorded[frameSlot])
        {
            return null;
        }

        int baseIndex = frameSlot * 2;
        ulong startTick = _mappedTimestamps[baseIndex];
        ulong endTick = _mappedTimestamps[baseIndex + 1];
        if (endTick < startTick)
        {
            return null;
        }

        return (endTick - startTick) * _ticksToMilliseconds;
    }

    /// <summary>Records the frame start GPU timestamp on <paramref name="commandList"/>.</summary>
    public void BeginFrame(ID3D12GraphicsCommandList commandList, int frameSlot)
    {
        if (_disposed || _queryHeap is null)
        {
            return;
        }

        commandList.EndQuery(_queryHeap, QueryType.Timestamp, (uint)(frameSlot * 2));
    }

    /// <summary>Records the frame end GPU timestamp and resolves both ticks into the readback buffer.</summary>
    public void EndFrame(ID3D12GraphicsCommandList commandList, int frameSlot)
    {
        if (_disposed || _queryHeap is null || _readbackBuffer is null)
        {
            return;
        }

        uint startIndex = (uint)(frameSlot * 2);
        commandList.EndQuery(_queryHeap, QueryType.Timestamp, startIndex + 1);
        commandList.ResolveQueryData(
            _queryHeap,
            QueryType.Timestamp,
            startIndex,
            2,
            _readbackBuffer,
            startIndex * sizeof(ulong));

        _slotRecorded[frameSlot] = true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_readbackBuffer is not null)
        {
            _readbackBuffer.Unmap(0);
            _readbackBuffer.Dispose();
        }

        _queryHeap?.Dispose();
    }
}
