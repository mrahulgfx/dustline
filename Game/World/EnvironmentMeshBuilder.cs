using System.Numerics;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Scene;

namespace Dustline.Game.World;

/// <summary>
/// Builds textured, normal-mapped environment meshes for Outpost 07's procedural desert terrain
/// and hangar signboard decals, matching the preserved <c>GameInRust</c> placement rules.
/// </summary>
public static class EnvironmentMeshBuilder
{
    /// <summary>Name of the walkable ground mesh.</summary>
    public const string TerrainName = "Outpost07Terrain";

    private const float TerrainTileRepeatMeters = 6.0f;

    // Vertex alpha holds the distance to the road's edge as (distance + 4 m) / 12 m; the shader decodes it.
    private const float RoadDistanceBiasMeters = 4f;
    private const float RoadDistanceRangeMeters = 12f;

    /// <summary>
    /// Evaluates the Outpost 07 desert terrain height (in meters) at world horizontal coordinates <c>(x, z)</c>,
    /// reproducing <c>places::desert(x, z)</c> from the preserved Dustline level definition:
    /// flat (<c>Y = 0</c>) across the central compound (<c>|x|, |z| &lt;= 20 m</c>), gently rolling into desert dunes outside.
    /// </summary>
    public static float SampleOutpostDesertHeight(float x, float z)
    {
        float edge = MathF.Max(MathF.Abs(x), MathF.Abs(z));
        float roll = (MathF.Sin((x * 0.33f) + (z * 0.17f)) * 0.46f)
            + (MathF.Cos(z * 0.48f) * 0.27f)
            + (MathF.Sin((x * 1.3f) + z) * 0.048f);

        float near = (SmoothStep(edge, 20f, 35f) * (0.4f + roll))
            + (SmoothStep(edge, 29f, 47f) * (3f + (2f * MathF.Sin((x * 0.2f) + (z * 0.18f)))));

        if (edge < 56f)
        {
            return near;
        }

        float dunes = (2.4f * MathF.Sin((x * 0.061f) + 1f) * MathF.Cos(z * 0.052f))
            + (1.1f * MathF.Sin((x * 0.13f) - (z * 0.09f)));
        float south = 13f * MathF.Exp(-Square((z - 106f) / 13f)) * (1f + (0.25f * MathF.Sin(x * 0.045f)));
        float north = 9f * MathF.Exp(-Square((z + 106f) / 16f));

        return near
            + (SmoothStep(edge, 56f, 80f) * (dunes + 2.4f + south + north))
            + (SmoothStep(edge, 118f, 150f) * 26f);
    }

    /// <summary>
    /// Creates the textured Outpost 07 desert terrain mesh covering <c>[-halfExtent, +halfExtent]</c> meters.
    /// </summary>
    public static ModelPrimitivePart CreateOutpostDesertTerrain(
        LevelEnvironment environment,
        float halfExtentMeters = 160f,
        float cellSizeMeters = 1.6f)
    {
        int gridCells = Math.Max(8, (int)MathF.Round((halfExtentMeters * 2f) / cellSizeMeters));
        float step = (halfExtentMeters * 2f) / gridCells;
        int stride = gridCells + 1;

        var vertices = new TexturedVertex[stride * stride];
        Vector3 minBounds = new(float.PositiveInfinity);
        Vector3 maxBounds = new(float.NegativeInfinity);

        float normalSampleDelta = step * 0.5f;

        for (int row = 0; row <= gridCells; row++)
        {
            float z = -halfExtentMeters + (row * step);
            for (int col = 0; col <= gridCells; col++)
            {
                float x = -halfExtentMeters + (col * step);
                float y = SampleOutpostDesertHeight(x, z);

                float slopeX = SampleOutpostDesertHeight(x - normalSampleDelta, z) - SampleOutpostDesertHeight(x + normalSampleDelta, z);
                float slopeZ = SampleOutpostDesertHeight(x, z - normalSampleDelta) - SampleOutpostDesertHeight(x, z + normalSampleDelta);
                Vector3 normal = Vector3.Normalize(new Vector3(slopeX, step, slopeZ));
                Vector3 tangentDir = Vector3.Normalize(Vector3.Cross(normal, Vector3.UnitZ));

                Vector3 pos = new(x, y, z);
                minBounds = Vector3.Min(minBounds, pos);
                maxBounds = Vector3.Max(maxBounds, pos);

                Vector2 uv = new(x / TerrainTileRepeatMeters, z / TerrainTileRepeatMeters);
                float roadDistance = environment.DistanceToRoadEdge(new Vector2(x, z));
                vertices[(row * stride) + col] = new TexturedVertex(
                    pos,
                    normal,
                    new Vector4(tangentDir, -1f),
                    uv,
                    new Vector4(Vector3.One, Math.Clamp(
                        (roadDistance + RoadDistanceBiasMeters) / RoadDistanceRangeMeters, 0f, 1f)));
            }
        }

        var indices = new uint[gridCells * gridCells * 6];
        int write = 0;
        for (int row = 0; row < gridCells; row++)
        {
            for (int col = 0; col < gridCells; col++)
            {
                uint k = (uint)((row * stride) + col);
                uint nextRow = k + (uint)stride;

                // Counter-clockwise winding when viewed from above (+Y).
                indices[write++] = k;
                indices[write++] = nextRow;
                indices[write++] = k + 1;

                indices[write++] = k + 1;
                indices[write++] = nextRow;
                indices[write++] = nextRow + 1;
            }
        }

        var terrainMaterial = new SurfaceMaterialDefinition
        {
            Name = "OutpostDesertGround",
            OverlayTextureKey = "Textures/asphalt.jpg",
            OverlayNormalTextureKey = "Textures/asphalt_normal.jpg",
            BaseColorFactor = new Vector4(1.04f, 0.98f, 0.90f, 1.0f),
            BaseColorTextureKey = "Textures/sandy_gravel_02.jpg",
            NormalTextureKey = "Textures/sandy_gravel_02_normal.jpg",
            RoughnessFactor = 0.94f,
            MetallicFactor = 0.0f
        };

        return new ModelPrimitivePart(
            TerrainName,
            vertices,
            indices,
            terrainMaterial,
            new AxisAlignedBox(minBounds, maxBounds));
    }

    /// <summary>
    /// Builds a double-sided alpha-masked vertical signboard quad for a <see cref="SignPlacement"/>.
    /// </summary>
    public static ModelPrimitivePart CreateSignboardQuad(in SignPlacement sign)
    {
        float halfW = sign.WidthMeters * 0.5f;
        float halfH = sign.HeightMeters * 0.5f;
        Vector3 center = sign.Position;

        Vector3 p0 = new(center.X - halfW, center.Y - halfH, center.Z);
        Vector3 p1 = new(center.X + halfW, center.Y - halfH, center.Z);
        Vector3 p2 = new(center.X + halfW, center.Y + halfH, center.Z);
        Vector3 p3 = new(center.X - halfW, center.Y + halfH, center.Z);

        Vector3 normal = Vector3.UnitZ;
        Vector4 tangent = new(1f, 0f, 0f, 1f);

        TexturedVertex[] vertices =
        [
            new(p0, normal, tangent, new Vector2(0f, 1f), Vector4.One),
            new(p1, normal, tangent, new Vector2(1f, 1f), Vector4.One),
            new(p2, normal, tangent, new Vector2(1f, 0f), Vector4.One),
            new(p3, normal, tangent, new Vector2(0f, 0f), Vector4.One)
        ];

        uint[] indices = [0, 1, 2, 0, 2, 3];

        var material = new SurfaceMaterialDefinition
        {
            Name = $"HangarSign_{sign.SignIndex}",
            BaseColorTextureKey = $"Textures/sign{sign.SignIndex}.png",
            AlphaMode = AlphaRenderMode.Mask,
            AlphaCutoff = 0.45f,
            RoughnessFactor = 0.90f,
            DoubleSided = true
        };

        var bounds = new AxisAlignedBox(
            new Vector3(p0.X, p0.Y, center.Z - 0.05f),
            new Vector3(p2.X, p2.Y, center.Z + 0.05f));

        return new ModelPrimitivePart($"Sign_{sign.SignIndex}", vertices, indices, material, bounds);
    }

    internal static float SmoothStep(float value, float edge0, float edge1)
    {
        float t = Math.Clamp((value - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    private static float Square(float x) => x * x;
}
