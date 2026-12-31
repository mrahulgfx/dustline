namespace Dustline.Engine.Resources.Models;

/// <summary>
/// One level-of-detail (LOD) representation of a loaded 3D model, containing all primitives active at that LOD.
/// </summary>
public sealed class ModelLodLevel
{
    /// <summary>
    /// Creates an LOD level containing one or more drawable primitive parts.
    /// </summary>
    public ModelLodLevel(int lodIndex, IReadOnlyList<ModelPrimitivePart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (lodIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lodIndex), lodIndex, "LOD index cannot be negative.");
        }

        if (parts.Count == 0)
        {
            throw new ArgumentException("An LOD level must contain at least one primitive part.", nameof(parts));
        }

        LodIndex = lodIndex;
        Parts = parts;

        int triangles = 0;
        for (int i = 0; i < parts.Count; i++)
        {
            triangles += parts[i].TriangleCount;
        }

        TriangleCount = triangles;
    }

    /// <summary>Zero-based LOD index (<c>0</c> = highest detail).</summary>
    public int LodIndex { get; }

    /// <summary>Primitives belonging to this LOD level.</summary>
    public IReadOnlyList<ModelPrimitivePart> Parts { get; }

    /// <summary>Total triangles across all primitives in this LOD level.</summary>
    public int TriangleCount { get; }
}
