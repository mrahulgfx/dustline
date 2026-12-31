using System.Numerics;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;

namespace Dustline.Engine.Rendering.Geometry;

/// <summary>
/// Builds validated, counter-clockwise indexed 3D triangle meshes for graphics validation milestones
/// and solid 3D Outpost 07 level geometry.
/// </summary>
public static class MeshBuilder
{
    private const float TallStructureThresholdMeters = 4.0f;
    private const float GroundTileMeters = 4.0f;

    // Palette normalized to [0, 1] matching the approved Phase 1 Outpost 07 look.
    private static readonly Vector4 TallStructureColor = new(190f / 255f, 159f / 255f, 122f / 255f, 1f);
    private static readonly Vector4 LowStructureColor = new(121f / 255f, 116f / 255f, 96f / 255f, 1f);
    private static readonly Vector4 DesertGroundColor = new(176f / 255f, 148f / 255f, 115f / 255f, 1f);

    /// <summary>
    /// Creates a colored triangle facing +Z (Milestone B validation geometry).
    /// </summary>
    public static IndexedMeshData CreateValidationTriangle()
    {
        GeometryVertex[] vertices =
        [
            new(new Vector3(0.0f, 0.6f, 0.0f), Vector3.UnitZ, new Vector2(0.5f, 0.0f), new Vector4(0.95f, 0.30f, 0.22f, 1f)),
            new(new Vector3(-0.6f, -0.5f, 0.0f), Vector3.UnitZ, new Vector2(0.0f, 1.0f), new Vector4(0.22f, 0.78f, 0.35f, 1f)),
            new(new Vector3(0.6f, -0.5f, 0.0f), Vector3.UnitZ, new Vector2(1.0f, 1.0f), new Vector4(0.24f, 0.52f, 0.94f, 1f))
        ];

        uint[] indices = [0, 1, 2];
        return new IndexedMeshData("ValidationTriangle", vertices, indices);
    }

    /// <summary>
    /// Creates a unit 3D cube centered at the origin with outward per-face normals and UVs (Milestone C).
    /// </summary>
    public static IndexedMeshData CreateUnitCube(Vector4 color)
    {
        var vertices = new List<GeometryVertex>(24);
        var indices = new List<uint>(36);
        AppendBox(vertices, indices, new Vector3(-0.5f), new Vector3(0.5f), color);
        return new IndexedMeshData("ValidationCube", vertices.ToArray(), indices.ToArray());
    }

    /// <summary>
    /// Creates overlapping 3D boxes at staggered depths to validate hardware depth testing (Milestone E).
    /// </summary>
    public static IndexedMeshData CreateDepthTestScene()
    {
        var vertices = new List<GeometryVertex>(72);
        var indices = new List<uint>(108);

        // Intentionally append the closer box BEFORE the farther boxes so only hardware depth testing
        // (not draw order) can resolve occlusion correctly.
        AppendBox(vertices, indices, new Vector3(-0.8f, 0.0f, -4.5f), new Vector3(0.8f, 2.2f, -3.2f), new Vector4(0.88f, 0.48f, 0.20f, 1f));
        AppendBox(vertices, indices, new Vector3(-2.4f, 0.0f, -8.0f), new Vector3(2.4f, 3.6f, -6.5f), new Vector4(0.28f, 0.58f, 0.78f, 1f));
        AppendBox(vertices, indices, new Vector3(-0.3f, 0.5f, -6.0f), new Vector3(1.8f, 2.8f, -4.8f), new Vector4(0.45f, 0.72f, 0.40f, 1f));

        return new IndexedMeshData("DepthTestScene", vertices.ToArray(), indices.ToArray());
    }

    /// <summary>
    /// Builds a single batched 3D mesh containing a flat ground plane and all static level collision boxes
    /// with outward face normals and world-space UVs (Milestone G).
    /// </summary>
    public static IndexedMeshData CreateOutpostBoxesMesh(
        IReadOnlyList<AxisAlignedBox> boxes,
        float groundHalfExtentMeters = CollisionWorld.DefaultWorldHalfExtentMeters)
    {
        ArgumentNullException.ThrowIfNull(boxes);

        if (!float.IsFinite(groundHalfExtentMeters) || groundHalfExtentMeters <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(groundHalfExtentMeters), groundHalfExtentMeters, "Ground half-extent must be positive.");
        }

        // 4 vertices / 6 indices for ground + 24 vertices / 36 indices per 3D box.
        var vertices = new List<GeometryVertex>(4 + (boxes.Count * 24));
        var indices = new List<uint>(6 + (boxes.Count * 36));

        AppendGroundPlane(vertices, indices, groundHalfExtentMeters);

        for (int index = 0; index < boxes.Count; index++)
        {
            AxisAlignedBox box = boxes[index];
            Vector4 color = box.Max.Y > TallStructureThresholdMeters ? TallStructureColor : LowStructureColor;
            AppendBox(vertices, indices, box.Min, box.Max, color);
        }

        return new IndexedMeshData("Outpost07SolidGeometry", vertices.ToArray(), indices.ToArray());
    }

    private static void AppendGroundPlane(
        List<GeometryVertex> vertices,
        List<uint> indices,
        float halfExtent)
    {
        float uvRepeat = (halfExtent * 2f) / GroundTileMeters;
        AppendQuad(
            vertices,
            indices,
            new Vector3(-halfExtent, 0f, halfExtent),
            new Vector3(halfExtent, 0f, halfExtent),
            new Vector3(halfExtent, 0f, -halfExtent),
            new Vector3(-halfExtent, 0f, -halfExtent),
            Vector3.UnitY,
            uvRepeat,
            uvRepeat,
            DesertGroundColor);
    }

    private static void AppendBox(
        List<GeometryVertex> vertices,
        List<uint> indices,
        Vector3 min,
        Vector3 max,
        Vector4 color)
    {
        float widthX = MathF.Max(0.01f, max.X - min.X);
        float heightY = MathF.Max(0.01f, max.Y - min.Y);
        float depthZ = MathF.Max(0.01f, max.Z - min.Z);

        // +X (East)
        AppendQuad(
            vertices, indices,
            new Vector3(max.X, min.Y, max.Z),
            new Vector3(max.X, min.Y, min.Z),
            new Vector3(max.X, max.Y, min.Z),
            new Vector3(max.X, max.Y, max.Z),
            Vector3.UnitX, depthZ, heightY, color);

        // -X (West)
        AppendQuad(
            vertices, indices,
            new Vector3(min.X, min.Y, min.Z),
            new Vector3(min.X, min.Y, max.Z),
            new Vector3(min.X, max.Y, max.Z),
            new Vector3(min.X, max.Y, min.Z),
            -Vector3.UnitX, depthZ, heightY, color);

        // +Y (Top)
        AppendQuad(
            vertices, indices,
            new Vector3(min.X, max.Y, max.Z),
            new Vector3(max.X, max.Y, max.Z),
            new Vector3(max.X, max.Y, min.Z),
            new Vector3(min.X, max.Y, min.Z),
            Vector3.UnitY, widthX, depthZ, color);

        // -Y (Bottom)
        AppendQuad(
            vertices, indices,
            new Vector3(min.X, min.Y, min.Z),
            new Vector3(max.X, min.Y, min.Z),
            new Vector3(max.X, min.Y, max.Z),
            new Vector3(min.X, min.Y, max.Z),
            -Vector3.UnitY, widthX, depthZ, color);

        // +Z (South)
        AppendQuad(
            vertices, indices,
            new Vector3(min.X, min.Y, max.Z),
            new Vector3(max.X, min.Y, max.Z),
            new Vector3(max.X, max.Y, max.Z),
            new Vector3(min.X, max.Y, max.Z),
            Vector3.UnitZ, widthX, heightY, color);

        // -Z (North)
        AppendQuad(
            vertices, indices,
            new Vector3(max.X, min.Y, min.Z),
            new Vector3(min.X, min.Y, min.Z),
            new Vector3(min.X, max.Y, min.Z),
            new Vector3(max.X, max.Y, min.Z),
            -Vector3.UnitZ, widthX, heightY, color);
    }

    private static void AppendQuad(
        List<GeometryVertex> vertices,
        List<uint> indices,
        Vector3 v0,
        Vector3 v1,
        Vector3 v2,
        Vector3 v3,
        Vector3 normal,
        float uScale,
        float vScale,
        Vector4 color)
    {
        uint baseIndex = (uint)vertices.Count;

        vertices.Add(new GeometryVertex(v0, normal, new Vector2(0f, vScale), color));
        vertices.Add(new GeometryVertex(v1, normal, new Vector2(uScale, vScale), color));
        vertices.Add(new GeometryVertex(v2, normal, new Vector2(uScale, 0f), color));
        vertices.Add(new GeometryVertex(v3, normal, new Vector2(0f, 0f), color));

        // Counter-clockwise winding when viewed along -normal (right-handed outward face).
        indices.Add(baseIndex + 0);
        indices.Add(baseIndex + 1);
        indices.Add(baseIndex + 2);
        indices.Add(baseIndex + 0);
        indices.Add(baseIndex + 2);
        indices.Add(baseIndex + 3);
    }
}
