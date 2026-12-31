using System.Numerics;
using System.Runtime.CompilerServices;
using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Resources;

/// <summary>
/// Persistently mapped upload buffer storing per-frame arrays of <see cref="Matrix4x4"/> instance world
/// matrices bound as <c>StructuredBuffer&lt;row_major float4x4&gt; : register(t4)</c> for hardware instancing.
/// </summary>
public sealed unsafe class FrameInstanceBufferRing : IDisposable
{
    private const int MatrixSizeInBytes = 64;

    private readonly ID3D12Resource _uploadBuffer;
    private readonly byte* _mappedBase;
    private readonly ulong _gpuBaseAddress;
    private readonly int _framesInFlight;
    private readonly int _maxInstancesPerFrame;
    private bool _disposed;

    /// <summary>Allocates and maps an instance world-matrix ring across <paramref name="framesInFlight"/> slots.</summary>
    public FrameInstanceBufferRing(ID3D12Device device, int framesInFlight, int maxInstancesPerFrame = 4096)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (framesInFlight <= 0 || maxInstancesPerFrame <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxInstancesPerFrame), "Capacity must be positive.");
        }

        _framesInFlight = framesInFlight;
        _maxInstancesPerFrame = maxInstancesPerFrame;

        ulong totalBytes = (ulong)framesInFlight * (ulong)maxInstancesPerFrame * MatrixSizeInBytes;
        _uploadBuffer = device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(totalBytes),
            ResourceStates.GenericRead);

        void* mapped = null;
        _uploadBuffer.Map(0, &mapped);
        _mappedBase = (byte*)mapped;
        _gpuBaseAddress = _uploadBuffer.GPUVirtualAddress;
    }

    /// <summary>Maximum number of instance matrices supported in a single frame.</summary>
    public int MaxInstancesPerFrame => _maxInstancesPerFrame;

    /// <summary>Returns the GPU virtual address of element 0 for <paramref name="frameSlot"/> (<c>register(t4)</c>).</summary>
    public ulong GetFrameGpuBaseAddress(int frameSlot)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        long frameByteOffset = (long)frameSlot * _maxInstancesPerFrame * MatrixSizeInBytes;
        return _gpuBaseAddress + (ulong)frameByteOffset;
    }

    /// <summary>
    /// Copies <paramref name="matrices"/> sequentially starting at <paramref name="destinationStartIndex"/>
    /// inside <paramref name="frameSlot"/> without heap allocations.
    /// </summary>
    public void WriteBatch(int frameSlot, int destinationStartIndex, ReadOnlySpan<Matrix4x4> matrices)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((uint)frameSlot >= (uint)_framesInFlight)
        {
            throw new ArgumentOutOfRangeException(nameof(frameSlot));
        }

        if (destinationStartIndex < 0 || destinationStartIndex + matrices.Length > _maxInstancesPerFrame)
        {
            throw new InvalidOperationException(
                $"Instance ring capacity exceeded ({destinationStartIndex + matrices.Length} > {_maxInstancesPerFrame}).");
        }

        long byteOffset = (((long)frameSlot * _maxInstancesPerFrame) + destinationStartIndex) * MatrixSizeInBytes;
        var destination = new Span<Matrix4x4>(_mappedBase + byteOffset, matrices.Length);
        matrices.CopyTo(destination);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _uploadBuffer.Unmap(0);
        _uploadBuffer.Dispose();
    }
}
