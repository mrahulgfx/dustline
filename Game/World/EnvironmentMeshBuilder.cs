using System.Numerics;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Resources.Textures;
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
    public static ModelPrimitivePart CreateOutpostDesertTerrain(LevelEnvironment environment) => CreateTerrain(environment, SampleOutpostDesertHeight);

    /// <summary>Creates the ground of any mission from its shape.</summary>
    public static ModelPrimitivePart CreateTerrain(LevelEnvironment environment, Func<float, float, float> heightAt)
    {
        float halfExtentMeters = environment.TerrainHalfExtentMeters;
        float cellSizeMeters = environment.TerrainCellMeters;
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
                float y = heightAt(x, z);

                float slopeX = heightAt(x - normalSampleDelta, z) - heightAt(x + normalSampleDelta, z);
                float slopeZ = heightAt(x, z - normalSampleDelta) - heightAt(x, z + normalSampleDelta);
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
            BaseColorFactor = new Vector4(environment.GroundColor[0], environment.GroundColor[1], environment.GroundColor[2], 1f),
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

    /// <summary>Still water as wide as the ground: dark, and a mirror for the sky.</summary>
    public static ModelPrimitivePart CreateWater(LevelEnvironment environment)
    {
        float half = environment.TerrainHalfExtentMeters;
        return CreateBoxes("Water", new SurfaceMaterialDefinition { Name = "water", BaseColorFactor = new Vector4(0.03f, 0.06f, 0.07f, 1f), RoughnessFactor = 0.07f },
            new AxisAlignedBox(new Vector3(-half, environment.WaterMeters - 0.1f, -half), new Vector3(half, environment.WaterMeters, half)));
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

    /// <summary>Height of the table top over the floor.</summary>
    public const float TableHeightMeters = 0.89f;

    /// <summary>The wooden table on which the manifest lies.</summary>
    /// <param name="floor">Middle of the table on the floor.</param>
    public static ModelPrimitivePart CreateTable(Vector3 floor)
    {
        const float top = 0.06f;
        AxisAlignedBox Part(float x, float y, float z, Vector3 size) => new(
            floor + new Vector3(x, y, z) - new Vector3(size.X / 2f, 0f, size.Z / 2f), floor + new Vector3(x, y + size.Y, z) + new Vector3(size.X / 2f, 0f, size.Z / 2f));
        var leg = new Vector3(0.07f, TableHeightMeters - top, 0.07f);
        return CreateBoxes("ManifestTable", DustlineMaterialCatalog.TryResolveSharedFinish("wood")!,
            Part(0f, TableHeightMeters - top, 0f, new Vector3(1.4f, top, 0.8f)),
            Part(-0.62f, 0f, -0.34f, leg), Part(0.62f, 0f, -0.34f, leg), Part(-0.62f, 0f, 0.34f, leg), Part(0.62f, 0f, 0.34f, leg));
    }

    /// <summary>The manifest: a bound book with its pages, resting on the origin.</summary>
    public static LoadedModelAsset CreateManifest()
    {
        ModelPrimitivePart cover = CreateBoxes("manifest_cover", new SurfaceMaterialDefinition { Name = "manifest_cover", BaseColorFactor = new Vector4(0.05f, 0.09f, 0.06f, 1f), RoughnessFactor = 0.6f },
            new AxisAlignedBox(new(-0.16f, 0f, -0.12f), new(0.16f, 0.008f, 0.12f)), new AxisAlignedBox(new(-0.16f, 0.042f, -0.12f), new(0.16f, 0.05f, 0.12f)),
            new AxisAlignedBox(new(-0.166f, 0f, -0.12f), new(-0.158f, 0.05f, 0.12f)));
        ModelPrimitivePart pages = CreateBoxes("manifest_pages", new SurfaceMaterialDefinition { Name = "manifest_pages", BaseColorFactor = new Vector4(0.62f, 0.57f, 0.45f, 1f), RoughnessFactor = 0.9f },
            new AxisAlignedBox(new(-0.157f, 0.008f, -0.114f), new(0.152f, 0.042f, 0.114f)));
        return new LoadedModelAsset("manifest", [new ModelLodLevel(0, [cover, pages])], cover.LocalBounds, new Dictionary<string, DecodedTextureData>());
    }

    /// <summary>A tiny lamp that is lit by itself.</summary>
    internal static LoadedModelAsset CreateLight(string name, Vector3 color, float halfMeters)
    {
        ModelPrimitivePart part = CreateBoxes(name, new SurfaceMaterialDefinition { Name = $"{name}_{color.X}", BaseColorFactor = new Vector4(0f, 0f, 0f, 1f), EmissiveFactor = color },
            new AxisAlignedBox(new Vector3(-halfMeters), new Vector3(halfMeters)));
        return new LoadedModelAsset($"{name}_{color.X}", [new ModelLodLevel(0, [part])], part.LocalBounds, new Dictionary<string, DecodedTextureData>());
    }

    /// <summary>Boxes with a flat picture on every side, one meter to a repeat.</summary>
    private static ModelPrimitivePart CreateBoxes(string name, SurfaceMaterialDefinition material, params ReadOnlySpan<AxisAlignedBox> boxes)
    {
        var vertices = new List<TexturedVertex>(boxes.Length * 24);
        var indices = new List<uint>(boxes.Length * 36);
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        ReadOnlySpan<(Vector3 Normal, Vector3 Along)> sides =
        [
            (Vector3.UnitX, -Vector3.UnitZ), (-Vector3.UnitX, Vector3.UnitZ), (Vector3.UnitY, Vector3.UnitX),
            (-Vector3.UnitY, Vector3.UnitX), (Vector3.UnitZ, Vector3.UnitX), (-Vector3.UnitZ, -Vector3.UnitX)
        ];
        foreach (AxisAlignedBox box in boxes)
        {
            Vector3 middle = (box.Min + box.Max) / 2f;
            Vector3 half = (box.Max - box.Min) / 2f;
            (min, max) = (Vector3.Min(min, box.Min), Vector3.Max(max, box.Max));
            foreach ((Vector3 normal, Vector3 along) in sides)
            {
                Vector3 up = Vector3.Cross(normal, along);
                uint first = (uint)vertices.Count;
                foreach ((float u, float v) in (ReadOnlySpan<(float, float)>)[(-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f)])
                {
                    Vector3 at = middle + ((normal + (along * u) + (up * v)) * half);
                    vertices.Add(new TexturedVertex(at, normal, new Vector4(along, 1f), new Vector2(Vector3.Dot(at, along), -Vector3.Dot(at, up)), Vector4.One));
                }

                indices.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
            }
        }

        return new ModelPrimitivePart(name, [.. vertices], [.. indices], material, new AxisAlignedBox(min, max));
    }

    internal static float SmoothStep(float value, float edge0, float edge1)
    {
        float t = Math.Clamp((value - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    private static float Square(float x) => x * x;
}
