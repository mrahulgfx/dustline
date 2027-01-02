using System.Numerics;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Resources.Textures;
using Dustline.Engine.Scene;
using Dustline.Game.Characters.Soldiers;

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
    private const float StoneDistanceMeters = 90f;
    private const float PineDistanceMeters = 230f;
    private const float TruckHalfWidthMeters = 1.2f;
    private const float TruckHalfLengthMeters = 3.75f;
    private const float TruckHeightMeters = 3.1f;

    public static string Root => Path.Combine(AppContext.BaseDirectory, "Assets");

    public static LevelData LoadLevel(string? root = null, string mission = "Outpost07")
    {
        string directory = Path.Combine(root ?? Root, "Maps", mission);
        RaidPlan plan = RaidPlan.Load(root ?? Root, mission);
        var environment = LevelEnvironment.Load(Path.Combine(directory, "environment.json"));
        var compound = GlbModelLoader.LoadFromFile(Path.Combine(directory, plan.Level + ".glb"),
            resolveFinish: DustlineMaterialCatalog.TryResolveSharedFinish);

        LevelEnvironment.Road? passRoad = environment.Roads.Count > 0 ? environment.Roads[0] : null;
        var ground = compound.LodLevels[0].Parts
            .Select(part => Single(IsMountain(part) ? MountainRingBuilder.Fit(part, passRoad) : part));
        LevelData level = LevelGeometryLoader.LoadFromFile(Path.Combine(directory, plan.Level + ".txt"));
        ModelInstances terrain = Single(EnvironmentMeshBuilder.CreateTerrain(environment, Lands.Of(mission)));
        var surface = new TerrainSurface(terrain.Model.LodLevels[0].Parts);
        // What the level draws without a box of its own, found by Tools/solids.py.
        string more = Path.Combine(directory, "solid.txt");
        AxisAlignedBox[] solid = [.. level.CollisionBoxes, .. File.Exists(more) ? LevelGeometryLoader.LoadFromFile(more).CollisionBoxes : [], .. RaidBoxes(plan, surface), .. environment.Props.SelectMany(prop => BoxOf(prop, surface))];
        (List<PropPlacement> plants, List<AxisAlignedBox> trunks) = Lands.Plant(mission, environment, solid, KeptClear(plan, SoldierPlacement.Load(Path.Combine(directory, "characters.json"))));
        return new LevelData(mission, [.. solid, .. trunks], [.. level.Props, .. plants], level.Signs)
        {
            Environment = environment,
            StaticGeometry = [.. ground, terrain,
                .. environment.WaterMeters > -90f ? new[] { Single(EnvironmentMeshBuilder.CreateWater(environment)) } : [],
                .. plan.Tables.Select(table => Single(EnvironmentMeshBuilder.CreateTable(new Vector3(table[0], surface.HeightAt(new Vector2(table[0], table[1])), table[1]))))]
        };
    }

    /// <summary>Where nothing large lies or grows: goals, the start, cameras, wherever the helicopter lands, and where guards stand, walk and come from.</summary>
    private static (Vector2 Place, float Meters)[] KeptClear(RaidPlan plan, SoldierPlacement people) =>
    [
        (new Vector2(plan.Start[0], plan.Start[1]), 6f), .. plan.Arrival.Select(point => (new Vector2(point[0], point[1]), 6f)),
        .. plan.Steps.Select(step => (step.Place, step.Goal is RaidGoal.Hold or RaidGoal.Board ? 15f : 7f)), .. plan.Cameras.Select(post => (new Vector2(post[0], post[1]), 5f)),
        .. plan.Opening.SelectMany(shot => new[] { 0f, 0.3f, 0.6f }.Select(part =>
            (new Vector2(float.Lerp(shot.From[0], shot.To[0], part), float.Lerp(shot.From[2], shot.To[2], part)), 6f))),
        (new Vector2(plan.ClosingFrom[0], plan.ClosingFrom[2]), 8f),
        .. plan.Crates.Select(post => (new Vector2(post[0], post[1]), 3.5f)), .. plan.Reinforcements.Select(place => (new Vector2(place[0], place[1]), 3f)), .. people.Soldiers.Select(soldier => (new Vector2(soldier.Position[0], soldier.Position[1]), 3f)),
        .. people.Soldiers.Where(soldier => soldier.Route is not null).SelectMany(soldier => soldier.Route!.Zip([.. soldier.Route!.Skip(1), soldier.Route![0]]))
            .SelectMany(way => Enumerable.Range(0, 20).Select(i => (Vector2.Lerp(new Vector2(way.First[0], way.First[1]), new Vector2(way.Second[0], way.Second[1]), i / 20f), 2.4f)))
    ];

    /// <summary>What nobody walks through where the environment has put a vehicle.</summary>
    private static AxisAlignedBox[] BoxOf(LevelEnvironment.GroundProp prop, TerrainSurface ground)
    {
        Vector3 half = prop.ModelId switch
        {
            // The helicopter's nose points along X.
            SetPieces.HelicopterModel => new(6.2f, 1.6f, 1.6f),
            "jeep" => new(1f, 1f, 2.1f),
            "truck" => new(TruckHalfWidthMeters, TruckHeightMeters / 2f, TruckHalfLengthMeters),
            SetPieces.DrumModel => new(0.3f, 0.45f, 0.3f),
            _ => default
        };
        return half == default ? [] : [Turned(new Vector3(prop.X, ground.HeightAt(new Vector2(prop.X, prop.Z)), prop.Z), prop.ModelId == SetPieces.HelicopterModel ? half : half * prop.Scale, prop.YawDegrees)];
    }

    /// <summary>A box that stands square to the world around one that is turned.</summary>
    private static AxisAlignedBox Turned(Vector3 foot, Vector3 half, float yawDegrees)
    {
        (float sin, float cos) = MathF.SinCos(float.DegreesToRadians(yawDegrees));
        float x = (half.X * MathF.Abs(cos)) + (half.Z * MathF.Abs(sin));
        float z = (half.X * MathF.Abs(sin)) + (half.Z * MathF.Abs(cos));
        return new(new Vector3(foot.X - x, foot.Y, foot.Z - z), new Vector3(foot.X + x, foot.Y + (half.Y * 2f), foot.Z + z));
    }

    /// <summary>What people cannot walk through where the raid has put something: trucks, tables, cameras and computers.</summary>
    private static AxisAlignedBox[] RaidBoxes(RaidPlan plan, TerrainSurface ground)
    {
        AxisAlignedBox Around(float[] place, Vector3 half) =>
            Turned(new Vector3(place[0], ground.HeightAt(new Vector2(place[0], place[1])), place[1]), half, 0f);
        return [.. plan.AllTrucks.Select(post => Turned(new Vector3(post[0], ground.HeightAt(new Vector2(post[0], post[1])), post[1]),
                new Vector3(TruckHalfWidthMeters, TruckHeightMeters / 2f, TruckHalfLengthMeters), post[2])),
            .. plan.Tables.Select(table => Around(table, new Vector3(0.7f, EnvironmentMeshBuilder.TableHeightMeters / 2f, 0.4f))),
            .. plan.Cameras.Select(post => Around(post, new Vector3(0.17f, 2.05f, 0.17f))),
            .. plan.Computers.Select(post => Around(post, new Vector3(0.45f, 0.95f, 0.45f))),
            .. plan.Crates.Select(post => Turned(new Vector3(post[0], ground.HeightAt(new Vector2(post[0], post[1])), post[1]), new Vector3(0.65f, 0.33f, 0.44f), post[2]))];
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
        RaidPlan plan = RaidPlan.Load(root, level.Name);
        TerrainSurface ground = IndexGround(level);
        IEnumerable<PropPlacement> Posts(string id, float[][] posts) => posts.Select(post =>
            new PropPlacement(id, new Vector3(post[0], ground.HeightAt(new Vector2(post[0], post[1])), post[1]), 1f, float.DegreesToRadians(post[2])));
        foreach (var group in PlaceProps(level).Concat(Posts("cctv", plan.Cameras)).Concat(Posts("terminal", plan.Computers)).Concat(Posts("crate", plan.Crates)).GroupBy(p => p.ModelId == "grass_bermuda_01" ? "grass" : p.ModelId))
        {
            if (!paths.TryGetValue(group.Key, out string? path))
            {
                throw new FileNotFoundException($"Outpost prop '{group.Key}' missing under {root}/Models.");
            }
            LoadedModelAsset loaded = helicopter is not null && group.Key == SetPieces.HelicopterModel ? helicopter
                : GlbModelLoader.LoadFromFile(path, group.Key, DustlineMaterialCatalog.TryResolvePropFinish, keepsPixels: group.Key == SetPieces.DrumModel);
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
                    "stone" => StoneDistanceMeters,
                    "pine" => PineDistanceMeters,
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
