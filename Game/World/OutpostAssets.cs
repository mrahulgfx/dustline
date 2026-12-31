using System.Numerics;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources;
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
    private const float ShrubDistanceMeters = 110f;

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
        return LevelGeometryLoader.LoadFromFile(Path.Combine(directory, "outpost.txt")) with
        {
            Environment = environment,
            StaticGeometry = [.. ground, Single(EnvironmentMeshBuilder.CreateOutpostDesertTerrain(environment))]
        };
    }

    /// <summary>Indexes the walkable desert ground.</summary>
    public static TerrainSurface IndexGround(LevelData level) => Index(level, part => part.Name == EnvironmentMeshBuilder.TerrainName);

    /// <summary>Indexes the mountains, which stand in the way instead of being walked on.</summary>
    public static TerrainSurface IndexMountains(LevelData level) => Index(level, IsMountain);

    public static IEnumerable<ModelInstances> Load(string root, LevelData level)
    {
        foreach (var model in level.StaticGeometry)
        {
            yield return model;
        }
        foreach (var sign in level.Signs)
        {
            yield return Single(EnvironmentMeshBuilder.CreateSignboardQuad(sign));
        }

        var paths = Directory.EnumerateFiles(Path.Combine(root, "Models"), "*.glb", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetFileNameWithoutExtension(path), StringComparer.OrdinalIgnoreCase);
        foreach (var group in PlaceProps(level).GroupBy(p => p.ModelId == "grass_bermuda_01" ? "grass" : p.ModelId))
        {
            if (!paths.TryGetValue(group.Key, out string? path))
            {
                throw new FileNotFoundException($"Outpost prop '{group.Key}' missing under {root}/Models.");
            }
            yield return new(GlbModelLoader.LoadFromFile(path, group.Key, DustlineMaterialCatalog.TryResolvePropFinish),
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
