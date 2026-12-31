using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Textures;

/// <summary>
/// Manages a shader-visible CBV/SRV/UAV descriptor heap for binding material texture tables
/// (<c>t0..t3</c>) to DirectX 12 pixel shaders without recreating descriptors on the render loop.
/// </summary>
public sealed class ShaderVisibleSrvHeap : IDisposable
{
    private readonly ID3D12DescriptorHeap _heap;
    private readonly int _descriptorStride;
    private readonly CpuDescriptorHandle _cpuStart;
    private readonly GpuDescriptorHandle _gpuStart;
    private int _nextFreeSlot;
    private bool _disposed;

    /// <summary>
    /// Allocates a shader-visible SRV descriptor heap with <paramref name="capacity"/> descriptor slots.
    /// </summary>
    public ShaderVisibleSrvHeap(ID3D12Device device, int capacity = 2048)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (capacity < 16)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "SRV heap capacity must be at least 16.");
        }

        Capacity = capacity;
        _heap = device.CreateDescriptorHeap(new DescriptorHeapDescription(
            DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView,
            (uint)capacity,
            DescriptorHeapFlags.ShaderVisible));

        _descriptorStride = (int)device.GetDescriptorHandleIncrementSize(
            DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView);
        _cpuStart = _heap.GetCPUDescriptorHandleForHeapStart();
        _gpuStart = _heap.GetGPUDescriptorHandleForHeapStart();
    }

    /// <summary>Underlying DirectX 12 descriptor heap.</summary>
    public ID3D12DescriptorHeap Heap => _heap;

    /// <summary>Total descriptor capacity.</summary>
    public int Capacity { get; }

    /// <summary>Number of descriptor slots currently allocated.</summary>
    public int AllocatedCount => _nextFreeSlot;

    /// <summary>
    /// Reserves <paramref name="count"/> contiguous descriptor slots and returns the starting slot index.
    /// </summary>
    public int AllocateBlock(int count)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "Block count must be positive.");
        }

        if (_nextFreeSlot + count > Capacity)
        {
            throw new InvalidOperationException(
                $"Shader-visible SRV heap exhausted ({_nextFreeSlot + count} > {Capacity} descriptors).");
        }

        int firstSlot = _nextFreeSlot;
        _nextFreeSlot += count;
        return firstSlot;
    }

    /// <summary>Returns the CPU handle for writing a descriptor into <paramref name="slotIndex"/>.</summary>
    public CpuDescriptorHandle GetCpuHandle(int slotIndex)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((uint)slotIndex >= (uint)Capacity)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        }

        return new CpuDescriptorHandle { Ptr = _cpuStart.Ptr + (nuint)(slotIndex * _descriptorStride) };
    }

    /// <summary>Returns the GPU handle for binding <paramref name="slotIndex"/> to a root descriptor table.</summary>
    public GpuDescriptorHandle GetGpuHandle(int slotIndex)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((uint)slotIndex >= (uint)Capacity)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        }

        return new GpuDescriptorHandle { Ptr = _gpuStart.Ptr + (ulong)(slotIndex * _descriptorStride) };
    }

    /// <summary>Resets slot allocation back to zero when unloading a scene (GPU must be idle first).</summary>
    public void Reset() => _nextFreeSlot = 0;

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
