using System.Runtime.CompilerServices;
using Dustline.Engine.Graphics.DirectX12.Commands;
using Dustline.Engine.Graphics.Resources;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Dustline.Engine.Graphics.DirectX12.Resources;

/// <summary>
/// Owns immutable GPU-resident (<c>HeapType.Default</c>) vertex and index buffers uploaded from
/// CPU <see cref="IndexedMeshData"/>.
/// </summary>
public sealed class GpuMeshBuffer : IDisposable
{
    private readonly ID3D12Resource _vertexBuffer;
    private readonly ID3D12Resource _indexBuffer;
    private bool _disposed;

    private GpuMeshBuffer(
        string name,
        ID3D12Resource vertexBuffer,
        ID3D12Resource indexBuffer,
        VertexBufferView vertexBufferView,
        IndexBufferView indexBufferView,
        int indexCount,
        int triangleCount)
    {
        Name = name;
        _vertexBuffer = vertexBuffer;
        _indexBuffer = indexBuffer;
        VertexBufferView = vertexBufferView;
        IndexBufferView = indexBufferView;
        IndexCount = indexCount;
        TriangleCount = triangleCount;
    }

    /// <summary>Diagnostic name of the uploaded mesh.</summary>
    public string Name { get; }

    /// <summary>Input Assembler vertex buffer view.</summary>
    public VertexBufferView VertexBufferView { get; }

    /// <summary>Input Assembler 32-bit index buffer view.</summary>
    public IndexBufferView IndexBufferView { get; }

    /// <summary>Number of 32-bit indices in this mesh.</summary>
    public int IndexCount { get; }

    /// <summary>Number of triangles in this mesh.</summary>
    public int TriangleCount { get; }

    /// <summary>
    /// Uploads <paramref name="mesh"/> into GPU-local VRAM via temporary staging buffers and waits
    /// until the transfer completes before releasing the staging memory.
    /// </summary>
    public static GpuMeshBuffer Upload(
        ID3D12Device device,
        CommandSubmissionContext commands,
        IndexedMeshData mesh)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(mesh);

        ulong vertexBytes = (ulong)(mesh.VertexCount * GeometryVertex.SizeInBytes);
        ulong indexBytes = (ulong)(mesh.IndexCount * sizeof(uint));

        ID3D12Resource vertexBuffer = device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Buffer(vertexBytes),
            ResourceStates.Common);

        ID3D12Resource indexBuffer = device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Buffer(indexBytes),
            ResourceStates.Common);

        using ID3D12Resource vertexUpload = CreatePopulatedUploadBuffer(device, mesh.Vertices, vertexBytes);
        using ID3D12Resource indexUpload = CreatePopulatedUploadBuffer(device, mesh.Indices, indexBytes);

        try
        {
            commands.ExecuteImmediateAndWait(commandList =>
            {
                // Buffers created in Common implicitly promote to CopyDest on first copy.
                commandList.CopyResource(vertexBuffer, vertexUpload);
                commandList.CopyResource(indexBuffer, indexUpload);

                // Transition both buffers out of CopyDest before the Input Assembler reads them so
                // the GPU flushes copy caches and synchronizes memory visibility.
                commandList.ResourceBarrierTransition(vertexBuffer, ResourceStates.CopyDest, ResourceStates.VertexAndConstantBuffer);
                commandList.ResourceBarrierTransition(indexBuffer, ResourceStates.CopyDest, ResourceStates.IndexBuffer);
            });
        }
        catch
        {
            vertexBuffer.Dispose();
            indexBuffer.Dispose();
            throw;
        }

        var vbv = new VertexBufferView(vertexBuffer.GPUVirtualAddress, (uint)vertexBytes, (uint)GeometryVertex.SizeInBytes);
        var ibv = new IndexBufferView(indexBuffer.GPUVirtualAddress, (uint)indexBytes, Format.R32_UInt);

        return new GpuMeshBuffer(mesh.Name, vertexBuffer, indexBuffer, vbv, ibv, mesh.IndexCount, mesh.TriangleCount);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _indexBuffer.Dispose();
        _vertexBuffer.Dispose();
    }

    private static unsafe ID3D12Resource CreatePopulatedUploadBuffer<T>(
        ID3D12Device device,
        ReadOnlySpan<T> source,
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
            var destination = new Span<T>(mapped, source.Length);
            source.CopyTo(destination);
        }
        finally
        {
            uploadBuffer.Unmap(0);
        }

        return uploadBuffer;
    }
}
