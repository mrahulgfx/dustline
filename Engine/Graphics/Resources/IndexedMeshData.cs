namespace Dustline.Engine.Graphics.Resources;

/// <summary>
/// Immutable CPU-side indexed triangle mesh ready for upload to GPU vertex and index buffers.
/// </summary>
/// <remarks>
/// Uses right-handed Y-up coordinates (meters) with counter-clockwise front-face winding
/// (<c>FrontCounterClockwise = true</c> in DirectX 12 rasterizer state).
/// </remarks>
public sealed class IndexedMeshData
{
    private readonly GeometryVertex[] _vertices;
    private readonly uint[] _indices;

    /// <summary>
    /// Creates a validated indexed triangle mesh.
    /// </summary>
    /// <param name="name">Descriptive mesh name used for diagnostics and GPU debug labels.</param>
    /// <param name="vertices">Vertex array.</param>
    /// <param name="indices">32-bit triangle index list whose count must be a non-zero multiple of 3.</param>
    public IndexedMeshData(string name, GeometryVertex[] vertices, uint[] indices)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(indices);

        if (vertices.Length == 0)
        {
            throw new ArgumentException("Mesh must contain at least one vertex.", nameof(vertices));
        }

        if (indices.Length == 0 || indices.Length % 3 != 0)
        {
            throw new ArgumentException("Mesh index count must be a non-zero multiple of 3.", nameof(indices));
        }

        uint vertexCount = (uint)vertices.Length;
        for (int i = 0; i < indices.Length; i++)
        {
            if (indices[i] >= vertexCount)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(indices),
                    indices[i],
                    $"Index at slot {i} exceeds vertex count {vertexCount}.");
            }
        }

        Name = name;
        _vertices = vertices;
        _indices = indices;
    }

    /// <summary>Diagnostic mesh label.</summary>
    public string Name { get; }

    /// <summary>Read-only span of vertices for zero-copy upload to GPU staging buffers.</summary>
    public ReadOnlySpan<GeometryVertex> Vertices => _vertices;

    /// <summary>Read-only span of 32-bit triangle indices for zero-copy GPU upload.</summary>
    public ReadOnlySpan<uint> Indices => _indices;

    /// <summary>Total number of vertices.</summary>
    public int VertexCount => _vertices.Length;

    /// <summary>Total number of indices.</summary>
    public int IndexCount => _indices.Length;

    /// <summary>Total number of triangles (<c>IndexCount / 3</c>).</summary>
    public int TriangleCount => _indices.Length / 3;
}
