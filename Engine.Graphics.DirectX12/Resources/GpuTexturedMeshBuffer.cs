using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Resources.Models;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Dustline.Engine.Graphics.DirectX12.Resources;

/// <summary>
/// Owns GPU-resident (<c>HeapType.Default</c>) 64-byte <see cref="TexturedVertex"/> and 32-bit index
/// buffers uploaded from a <see cref="ModelPrimitivePart"/>.
/// </summary>
public sealed class GpuTexturedMeshBuffer : IDisposable
{
    private readonly List<ID3D12Resource> _buffers;
    private bool _disposed;

    private GpuTexturedMeshBuffer(
        string name,
        List<ID3D12Resource> buffers,
        VertexBufferView vertexBufferView,
        IndexBufferView indexBufferView,
        VertexBufferView influenceBufferView,
        int indexCount,
        int triangleCount)
    {
        Name = name;
        _buffers = buffers;
        InfluenceBufferView = influenceBufferView;
        VertexBufferView = vertexBufferView;
        IndexBufferView = indexBufferView;
        IndexCount = indexCount;
        TriangleCount = triangleCount;
    }

    /// <summary>Diagnostic primitive name.</summary>
    public string Name { get; }

    /// <summary>Input Assembler vertex buffer view (64-byte stride).</summary>
    public VertexBufferView VertexBufferView { get; }

    /// <summary>Input Assembler 32-bit index buffer view.</summary>
    public IndexBufferView IndexBufferView { get; }

    /// <summary>Joints and weights of every vertex. Empty for a rigid mesh.</summary>
    public VertexBufferView InfluenceBufferView { get; }

    /// <summary>Total index count.</summary>
    public int IndexCount { get; }

    /// <summary>Total triangle count.</summary>
    public int TriangleCount { get; }

    /// <summary>
    /// Records GPU buffer copies and <c>CopyDest -&gt; VertexAndConstantBuffer / IndexBuffer</c> barriers
    /// onto an open <paramref name="commandList"/> so an entire scene's meshes can upload in one submission.
    /// Staging buffers are appended to <paramref name="stagingTrash"/> for disposal after the upload fence retires.
    /// </summary>
    public static GpuTexturedMeshBuffer RecordUpload(
        ID3D12Device device,
        ID3D12GraphicsCommandList commandList,
        ModelPrimitivePart part,
        List<IDisposable> stagingTrash)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(commandList);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(stagingTrash);

        var owned = new List<ID3D12Resource>(3);
        ID3D12Resource Upload<T>(ReadOnlySpan<T> data, int stride, ResourceStates state) where T : unmanaged
        {
            ulong bytes = (ulong)data.Length * (ulong)stride;
            ID3D12Resource buffer = device.CreateCommittedResource(
                new HeapProperties(HeapType.Default),
                HeapFlags.None,
                ResourceDescription.Buffer(bytes),
                ResourceStates.Common);
            owned.Add(buffer);
            ID3D12Resource staging = CreateStagingBuffer(device, data, bytes);
            stagingTrash.Add(staging);
            commandList.CopyResource(buffer, staging);
            commandList.ResourceBarrierTransition(buffer, ResourceStates.CopyDest, state);
            return buffer;
        }

        try
        {
            ID3D12Resource vertices = Upload(part.Vertices, TexturedVertex.SizeInBytes, ResourceStates.VertexAndConstantBuffer);
            ID3D12Resource indices = Upload(part.Indices, sizeof(uint), ResourceStates.IndexBuffer);
            VertexBufferView influences = default;
            if (part.Influences.Length > 0)
            {
                ID3D12Resource buffer = Upload<SkinInfluence>(part.Influences, SkinInfluence.SizeInBytes, ResourceStates.VertexAndConstantBuffer);
                influences = new VertexBufferView(buffer.GPUVirtualAddress,
                    (uint)(part.Influences.Length * SkinInfluence.SizeInBytes), SkinInfluence.SizeInBytes);
            }

            return new GpuTexturedMeshBuffer(
                part.Name,
                owned,
                new VertexBufferView(vertices.GPUVirtualAddress, (uint)(part.VertexCount * TexturedVertex.SizeInBytes), TexturedVertex.SizeInBytes),
                new IndexBufferView(indices.GPUVirtualAddress, (uint)(part.IndexCount * sizeof(uint)), Format.R32_UInt),
                influences,
                part.IndexCount,
                part.TriangleCount);
        }
        catch
        {
            owned.ForEach(buffer => buffer.Dispose());
            throw;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _buffers.ForEach(buffer => buffer.Dispose());
    }

    private static unsafe ID3D12Resource CreateStagingBuffer<T>(
        ID3D12Device device,
        ReadOnlySpan<T> data,
        ulong sizeInBytes) where T : unmanaged
    {
        ID3D12Resource uploadBuffer = device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(sizeInBytes),
            ResourceStates.GenericRead);

        void* mapped = null;
        uploadBuffer.Map(0, &mapped);
        try
        {
            data.CopyTo(new Span<T>(mapped, data.Length));
        }
        finally
        {
            uploadBuffer.Unmap(0);
        }

        return uploadBuffer;
    }
}
