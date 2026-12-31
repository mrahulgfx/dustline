using System.Numerics;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Resources.Textures;
using Dustline.Engine.Scene;

namespace Dustline.Game.World;

/// <summary>Loads Outpost 07 and groups its static models for the renderer.</summary>
public static class OutpostAssets
{
    // Plants and loose stones are dropped where a structure, or a mountain, stands this far over the ground.
    private const float StructureClearanceMeters = 0.02f;
    private const float BuriedMeters = 0.6f;
    // Props the environment adds stand on the lowest ground within this reach, so no corner hangs in the air.
    private const float FootingReachMeters = 1.2f;
    private const float GrassDistanceMeters = 60f;
    // The headquarters are only drawn from inside. The ground over them is farther away than this.
    private const float RoomDistanceMeters = 12f;
    private const float ShrubDistanceMeters = 110f;
    private const float TruckHalfWidthMeters = 1.2f;
    private const float TruckHalfLengthMeters = 3.75f;
    private const float TruckHeightMeters = 3.1f;

    public static string Root => Path.Combine(AppContext.BaseDirectory, "Assets");

    public static LevelData LoadLevel(string? root = null)
    {
        string directory = Path.Combine(root ?? Root, "Maps", "Outpost07");
        var environment = LevelEnvironment.Load(Path.Combine(directory, "environment.json"));
        var compound = GlbModelLoader.LoadFromFile(Path.Combine(directory, "outpost.glb"),
            resolveFinish: DustlineMaterialCatalog.TryResolveSharedFinish);

        LevelEnvironment.Road? passRoad = environment.Roads.Count > 0 ? environment.Roads[0] : null;
        var ground = compound.LodLevels[0].Parts
            .Select(part => Single(IsMountain(part) ? MountainRingBuilder.Fit(part, passRoad) : part));
        RaidPlan plan = RaidPlan.Load(root ?? Root);
        LevelData level = LevelGeometryLoader.LoadFromFile(Path.Combine(directory, "outpost.txt"));
        level = new LevelData(level.Name, [.. level.CollisionBoxes, .. RaidBoxes(plan)], level.Props, level.Signs)
        {
            Environment = environment,
            StaticGeometry = [.. ground, Single(EnvironmentMeshBuilder.CreateOutpostDesertTerrain(environment))]
        };
        var table = new Vector2(plan.Table[0], plan.Table[1]);
        return level with
        {
            StaticGeometry = [.. level.StaticGeometry, Single(EnvironmentMeshBuilder.CreateTable(new Vector3(table.X, IndexGround(level).HeightAt(table), table.Y)))]
        };
    }

    /// <summary>What people cannot walk through where the raid has put something: the fuel truck and the table.</summary>
    private static AxisAlignedBox[] RaidBoxes(RaidPlan plan)
    {
        static AxisAlignedBox Around(float[] place, Vector3 half) =>
            new(new Vector3(place[0] - half.X, 0f, place[1] - half.Z), new Vector3(place[0] + half.X, half.Y * 2f, place[1] + half.Z));
        // Boxes stand square to the world, and so does the truck.
        (float sin, float cos) = MathF.SinCos(float.DegreesToRadians(plan.TruckYawDegrees));
        var truck = new Vector3((TruckHalfWidthMeters * MathF.Abs(cos)) + (TruckHalfLengthMeters * MathF.Abs(sin)), TruckHeightMeters / 2f,
            (TruckHalfWidthMeters * MathF.Abs(sin)) + (TruckHalfLengthMeters * MathF.Abs(cos)));
        return [Around(plan.Truck, truck), Around(plan.Table, new Vector3(0.7f, EnvironmentMeshBuilder.TableHeightMeters / 2f, 0.4f)),
            .. plan.Cameras.Select(post => Around(post, new Vector3(0.17f, 2.05f, 0.17f))),
            .. plan.Computers.Select(post => Around(post, new Vector3(0.45f, 0.95f, 0.45f)))];
    }

    /// <summary>Indexes the walkable desert ground.</summary>
    public static TerrainSurface IndexGround(LevelData level) => Index(level, part => part.Name == EnvironmentMeshBuilder.TerrainName);

    /// <summary>Indexes the mountains, which stand in the way instead of being walked on.</summary>
    public static TerrainSurface IndexMountains(LevelData level) => Index(level, IsMountain);

    /// <summary>Everything that stands still, with drums painted red because they burst when shot.</summary>
    /// <param name="root">The assets directory.</param>
    /// <param name="level">The level.</param>
    /// <param name="helicopter">The helicopter if it is loaded already. Its pictures take a while to unpack.</param>
    public static IEnumerable<ModelInstances> Load(string root, LevelData level, LoadedModelAsset? helicopter = null)
    {
        foreach (var model in level.StaticGeometry)
        {
            yield return model;
        }
        foreach (var sign in level.Signs)
        {
            yield return Single(EnvironmentMeshBuilder.CreateSignboardQuad(sign));
        }

        // Underground nothing weathers, and white stone would outshine the screens.
        yield return new(GlbModelLoader.LoadFromFile(Path.Combine(root, "Maps", "Headquarters", "headquarters.glb"), "headquarters",
            name => DustlineMaterialCatalog.TryResolveSharedFinish(name) is SurfaceMaterialDefinition finish
                ? finish with { Weathering = 0f, BaseColorFactor = name == "floor" ? new Vector4(0.30f, 0.32f, 0.34f, 1f) : new Vector4(0.62f, 0.68f, 0.74f, 1f) } : null),
            [Matrix4x4.CreateTranslation(RaidCast.Room)]) { MaxDistanceMeters = RoomDistanceMeters };

        var paths = Directory.EnumerateFiles(Path.Combine(root, "Models"), "*.glb", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path), StringComparer.OrdinalIgnoreCase);
        RaidPlan plan = RaidPlan.Load(root);
        TerrainSurface ground = IndexGround(level);
        IEnumerable<PropPlacement> Posts(string id, float[][] posts) => posts.Select(post =>
            new PropPlacement(id, new Vector3(post[0], ground.HeightAt(new Vector2(post[0], post[1])), post[1]), 1f, float.DegreesToRadians(post[2])));
        foreach (var group in PlaceProps(level).Concat(Posts("cctv", plan.Cameras)).Concat(Posts("terminal", plan.Computers)).GroupBy(p => p.ModelId == "grass_bermuda_01" ? "grass" : p.ModelId))
        {
            if (!paths.TryGetValue(group.Key, out string? path))
            {
                throw new FileNotFoundException($"Outpost prop '{group.Key}' missing under {root}/Models.");
            }
            LoadedModelAsset loaded = helicopter is not null && group.Key == SetPieces.HelicopterModel ? helicopter
                : GlbModelLoader.LoadFromFile(path, group.Key, DustlineMaterialCatalog.TryResolvePropFinish);
            if (group.Key == "cctv")
            {
                // Their heads turn, so they are drawn with what moves.
                loaded = new LoadedModelAsset(loaded.AssetPath, [.. loaded.LodLevels.Select(lod => new ModelLodLevel(lod.LodIndex,
                    [.. lod.Parts.Where(part => !part.Name.Contains("head", StringComparison.Ordinal))]))], loaded.LocalBounds, loaded.EmbeddedTextures);
            }

            if (group.Key == SetPieces.DrumModel)
            {
                PaintRed(loaded);
            }

            yield return new(loaded,
                group.Select(prop => prop.CreateWorldMatrix()).ToArray())
            {
                MaxDistanceMeters = group.Key switch
                {
                    "grass" => GrassDistanceMeters,
                    "shrub_04" => ShrubDistanceMeters,
                    _ => ModelInstances.DefaultMaxDistanceMeters
                }
            };
        }
    }

    /// <summary>Turns the blue paint of the drums red and leaves bare metal and rubber as they are.</summary>
    private static void PaintRed(LoadedModelAsset drum)
    {
        string? paint = drum.LodLevels[0].Parts[0].Material.BaseColorTextureKey;
        if (paint is null || !drum.EmbeddedTextures.TryGetValue(paint, out DecodedTextureData? picture))
        {
            return;
        }

        foreach (TextureMipLevel level in picture.MipLevels)
        {
            byte[] bytes = level.Bytes;
            for (int i = 0; i < bytes.Length; i += 4)
            {
                float share = Math.Clamp((bytes[i + 2] - bytes[i]) / 28f, 0f, 1f);
                float tone = (0.3f * bytes[i]) + (0.55f * bytes[i + 1]) + (0.15f * bytes[i + 2]);
                bytes[i] = (byte)float.Lerp(bytes[i], MathF.Min(255f, (tone * 1.75f) + 18f), share);
                bytes[i + 1] = (byte)float.Lerp(bytes[i + 1], (tone * 0.42f) + 6f, share);
                bytes[i + 2] = (byte)float.Lerp(bytes[i + 2], (tone * 0.3f) + 4f, share);
            }
        }
    }

    /// <summary>All props to draw: the level's own without plants and stones indoors or on roads, then the environment's.</summary>
    public static IEnumerable<PropPlacement> PlaceProps(LevelData level)
    {
        TerrainSurface ground = IndexGround(level);
        TerrainSurface mountains = IndexMountains(level);
        TerrainSurface structures = Index(level, part => part.Material.Name is "concrete" or "metal");

        bool Belongs(PropPlacement prop)
        {
            bool isStone = prop.ModelId is "rock_09" or "namaqualand_boulder_02";
            bool isTree = prop.ModelId == "quiver_tree_01";
            if (!isStone && !isTree && prop.ModelId is not ("grass_bermuda_01" or "shrub_04"))
            {
                return true;
            }

            var at = new Vector2(prop.Position.X, prop.Position.Z);
            float height = ground.HeightAt(at);
            bool isSolid = level.CollisionBoxes.Any(box => box.IntersectsVerticalColumn(at, 0f, BuriedMeters, height));
            if (isSolid)
            {
                // Trees and boulders bring their own collision box. Grass and shrubs would grow inside something.
                return isStone || isTree;
            }

            return structures.HeightAt(at) < height + StructureClearanceMeters
                && mountains.HeightAt(at) < height + BuriedMeters
                && level.Environment.DistanceToRoadEdge(at) > 0f;
        }

        foreach (var prop in level.Props)
        {
            if (Belongs(prop))
            {
                yield return prop;
            }
        }
        foreach (var prop in level.Environment.Props)
        {
            float footing = new[] { -Vector2.UnitX, Vector2.UnitX, -Vector2.UnitY, Vector2.UnitY }
                .Min(side => ground.HeightAt(new Vector2(prop.X, prop.Z) + (side * FootingReachMeters)));
            yield return new PropPlacement(prop.ModelId, new Vector3(prop.X, footing, prop.Z),
                prop.Scale, prop.YawDegrees * MathF.PI / 180f);
        }
    }

    private static bool IsMountain(ModelPrimitivePart part) => part.Material.Name == "ridge";

    private static TerrainSurface Index(LevelData level, Func<ModelPrimitivePart, bool> include) =>
        new(level.StaticGeometry.SelectMany(group => group.Model.LodLevels[0].Parts).Where(include));

    private static ModelInstances Single(ModelPrimitivePart part) =>
        new(new LoadedModelAsset(part.Name, [new ModelLodLevel(0, [part])], part.LocalBounds,
            new Dictionary<string, DecodedTextureData>()), [Matrix4x4.Identity]);
}
