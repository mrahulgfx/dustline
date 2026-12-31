using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Materials;

namespace Dustline.Engine.Resources.Models;

/// <summary>
/// Single drawable sub-mesh primitive with pre-transformed model-space vertices, 32-bit triangle indices,
/// material definition, and local axis-aligned bounding box.
/// </summary>
public sealed class ModelPrimitivePart
{
    private readonly TexturedVertex[] _vertices;
    private readonly uint[] _indices;

    /// <summary>
    /// Creates a validated textured mesh primitive part.
    /// </summary>
    public ModelPrimitivePart(
        string name,
        TexturedVertex[] vertices,
        uint[] indices,
        SurfaceMaterialDefinition material,
        AxisAlignedBox localBounds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(indices);
        ArgumentNullException.ThrowIfNull(material);

        if (vertices.Length == 0 || indices.Length == 0 || indices.Length % 3 != 0)
        {
            throw new ArgumentException($"Primitive '{name}' must have non-empty vertices and triangle indices.");
        }

        Name = name;
        _vertices = vertices;
        _indices = indices;
        Material = material;
        LocalBounds = localBounds;
    }

    /// <summary>Diagnostic mesh/primitive identifier.</summary>
    public string Name { get; }

    /// <summary>Read-only span of 64-byte textured vertices.</summary>
    public ReadOnlySpan<TexturedVertex> Vertices => _vertices;

    /// <summary>Read-only span of 32-bit triangle indices.</summary>
    public ReadOnlySpan<uint> Indices => _indices;

    /// <summary>Vertex count.</summary>
    public int VertexCount => _vertices.Length;

    /// <summary>Index count.</summary>
    public int IndexCount => _indices.Length;

    /// <summary>Triangle count (<c>IndexCount / 3</c>).</summary>
    public int TriangleCount => _indices.Length / 3;

    /// <summary>Joints and weights of every vertex for a skinned mesh, otherwise empty.</summary>
    public SkinInfluence[] Influences { get; init; } = [];

    /// <summary>Resolved PBR-ready material definition for this primitive.</summary>
    public SurfaceMaterialDefinition Material { get; }

    /// <summary>Model-space axis-aligned bounding box in meters.</summary>
    public AxisAlignedBox LocalBounds { get; }
}
