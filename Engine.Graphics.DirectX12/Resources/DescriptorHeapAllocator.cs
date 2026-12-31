using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Resources;

/// <summary>
/// Owns a DirectX 12 descriptor heap and computes CPU descriptor handles by slot index.
/// </summary>
public sealed class DescriptorHeapAllocator : IDisposable
{
    private readonly ID3D12DescriptorHeap _heap;
    private readonly int _descriptorSize;
    private readonly CpuDescriptorHandle _cpuStart;
    private bool _disposed;

    /// <summary>Allocates a DirectX 12 descriptor heap of the requested type and capacity.</summary>
    public DescriptorHeapAllocator(
        ID3D12Device device,
        DescriptorHeapType type,
        int capacity,
        DescriptorHeapFlags flags = DescriptorHeapFlags.None)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "Descriptor heap capacity must be positive.");
        }

        Capacity = capacity;
        _heap = device.CreateDescriptorHeap(new DescriptorHeapDescription(type, (uint)capacity, flags));
        _descriptorSize = (int)device.GetDescriptorHandleIncrementSize(type);
        _cpuStart = _heap.GetCPUDescriptorHandleForHeapStart();
    }

    /// <summary>Total descriptor slots in this heap.</summary>
    public int Capacity { get; }

    /// <summary>Underlying DirectX 12 descriptor heap.</summary>
    public ID3D12DescriptorHeap Heap => _heap;

    /// <summary>Returns the CPU descriptor handle for the requested zero-based slot.</summary>
    public CpuDescriptorHandle GetCpuHandle(int index)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((uint)index >= (uint)Capacity)
        {
            throw new ArgumentOutOfRangeException(nameof(index), index, $"Descriptor index must be in [0, {Capacity}).");
        }

        return new CpuDescriptorHandle { Ptr = _cpuStart.Ptr + (nuint)(index * _descriptorSize) };
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _heap.Dispose();
    }
}
