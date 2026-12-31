using System.Runtime.CompilerServices;
using Dustline.Engine.Graphics.Resources;
using Vortice.Direct3D12;

namespace Dustline.Engine.Graphics.DirectX12.Resources;

/// <summary>
/// Persistently mapped upload ring storing one 256-byte-aligned <see cref="SceneFrameConstants"/> slot
/// per frame-in-flight so per-frame constant updates perform zero heap allocations and never overwrite
/// data still being read by the GPU.
/// </summary>
public sealed unsafe class FrameConstantBufferRing : IDisposable
{
    private readonly ID3D12Resource _uploadBuffer;
    private readonly byte* _mappedBase;
    private readonly ulong _gpuBaseAddress;
    private readonly int _slotCount;
    private bool _disposed;

    /// <summary>Allocates and persistently maps a 256-byte-aligned constant buffer ring.</summary>
    public FrameConstantBufferRing(ID3D12Device device, int framesInFlight)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (framesInFlight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(framesInFlight), framesInFlight, "Frames in flight must be positive.");
        }

        _slotCount = framesInFlight;
        ulong totalBytes = (ulong)(framesInFlight * SceneFrameConstants.RequiredAlignmentBytes);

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

    /// <summary>
    /// Writes <paramref name="constants"/> into the persistently mapped slot for <paramref name="frameSlot"/>
    /// and returns its 256-byte-aligned GPU virtual address for root CBV binding.
    /// </summary>
    public ulong WriteFrame(int frameSlot, in SceneFrameConstants constants)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if ((uint)frameSlot >= (uint)_slotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(frameSlot), frameSlot, $"Frame slot must be in [0, {_slotCount}).");
        }

        int byteOffset = frameSlot * SceneFrameConstants.RequiredAlignmentBytes;
        Unsafe.WriteUnaligned(_mappedBase + byteOffset, constants);
        return _gpuBaseAddress + (ulong)byteOffset;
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
