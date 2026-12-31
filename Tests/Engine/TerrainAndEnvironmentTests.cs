using System.Numerics;
using Dustline.Engine.Core;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Scene;
using Dustline.Game.Characters.Player;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

internal static class TerrainAndEnvironmentTests
{
    private const float Radius = 0.3f;
    private const float Height = 1.8f;

    // One authored level serves every check that needs the real map. Loading it takes most of a second.
    private static readonly Lazy<LevelData> Outpost = new(() => OutpostAssets.LoadLevel());

    public static void Register(TestRunner runner)
    {
        runner.Run("Terrain: height is interpolated inside a triangle and across cells, also below zero", InterpolatesHeights);
        runner.Run("Terrain: overlapping surfaces answer with the topmost, unmapped ground is flat", OverlapAndUnmapped);
        runner.Run("Terrain: walking climbs and descends gentle slopes and is stopped by steep ones", SlopeLimit);
        runner.Run("Terrain: mountains block only where they stand above the ground", MountainsBlock);
        runner.Run("Terrain: walls on high ground stop the player at that height", ElevatedCollision);
        runner.Run("Terrain: height queries allocate nothing", QueriesDoNotAllocate);
        runner.Run("Outpost: the camera follows the ground through the south gate up to the roadblock", WalkThroughThePass);
        runner.Run("Outpost: every reachable place is inside the bounds and clear of the mountains", ReachableAreaIsSound);
        runner.Run("Outpost: mountains clear the compound and leave no hollow back", MountainsAreClosed);
        runner.Run("Outpost: nothing grows indoors, on roads or inside mountains", VegetationPlacement);
        runner.Run("Environment: map data is validated and matches the approved sun", EnvironmentValidation);
    }

    /// <summary>A sheet over [-size, size] whose height is <paramref name="height"/> at its four corners.</summary>
    private static TerrainSurface Sheet(float size, Func<float, float, float> height)
    {
        TexturedVertex Corner(float x, float z) =>
            new(new Vector3(x, height(x, z), z), Vector3.UnitY, Vector4.UnitX, Vector2.Zero, Vector4.One);
        return new TerrainSurface([new ModelPrimitivePart("sheet",
            [Corner(-size, -size), Corner(-size, size), Corner(size, size), Corner(size, -size)], [0, 1, 2, 0, 2, 3],
            SurfaceMaterialDefinition.CreateDefault(), default)]);
    }

    private static void InterpolatesHeights()
    {
        TerrainSurface slope = Sheet(10f, (x, z) => (0.4f * x) - (0.2f * z) - 1f);
        // 1.999 and 2.001 lie on both sides of a lookup cell edge.
        foreach (var (x, z) in new[] { (0f, 0f), (3.3f, -7.1f), (-9f, 9f), (1.999f, 4f), (2.001f, 4f), (-2f, -2f) })
        {
            TestRunner.AssertNear(slope.HeightAt(new Vector2(x, z)), (0.4f * x) - (0.2f * z) - 1f, 1e-4f, $"Height at {x}, {z}");
        }
    }

    private static void OverlapAndUnmapped()
    {
        ModelPrimitivePart Level(float y) => new("level",
            [.. new[] { (-5f, -5f), (-5f, 5f), (5f, 5f) }.Select(p => new TexturedVertex(
                new Vector3(p.Item1, y, p.Item2), Vector3.UnitY, Vector4.UnitX, Vector2.Zero, Vector4.One))],
            [0, 1, 2], SurfaceMaterialDefinition.CreateDefault(), default);
        var surface = new TerrainSurface([Level(2f), Level(5f), Level(-1f)]);
        TestRunner.AssertNear(surface.HeightAt(new Vector2(-2f, 2f)), 5f, 1e-5f, "Topmost of three surfaces");
        TestRunner.AssertTrue(float.IsNegativeInfinity(surface.HeightAt(new Vector2(50f, 0f))), "Unmapped ground has no height.");
        TestRunner.AssertNear(new CollisionWorld([], terrain: surface).GroundHeight(new Vector2(50f, 0f)), 0f, 0f, "Outside the terrain");
        TestRunner.AssertNear(new CollisionWorld([]).GroundHeight(Vector2.One), 0f, 0f, "Without terrain");
    }

    private static void SlopeLimit()
    {
        Vector2 Walk(float grade, Vector2 step)
        {
            var world = new CollisionWorld([], terrain: Sheet(20f, (x, _) => grade * x));
            Vector2 position = Vector2.Zero;
            for (int i = 0; i < 60; i++)
            {
                position = world.ResolveHorizontalMovement(position, step, Radius, Height);
            }

            return position;
        }

        var east = new Vector2(1f / 15f, 0f);
        TestRunner.AssertNear(Walk(0.7f, east).X, 4f, 1e-3f, "Climb a gentle slope");
        TestRunner.AssertNear(Walk(0.7f, -east).X, -4f, 1e-3f, "Descend a gentle slope");
        TestRunner.AssertNear(Walk(1.6f, east).X, 0f, 1e-6f, "Climb a cliff");
        TestRunner.AssertNear(Walk(1.6f, new Vector2(1f / 15f, 1f / 15f)).Y, 4f, 1e-3f, "Slide along a cliff");
    }

    private static void MountainsBlock()
    {
        var world = new CollisionWorld([], terrain: Sheet(20f, (_, _) => -0.5f), mountains: Sheet(20f, (x, _) => x - 3f));
        TestRunner.AssertTrue(!world.IsBlocked(new Vector2(2.4f, 0f), Radius, Height), "The foot of a mountain lies underground.");
        TestRunner.AssertTrue(world.IsBlocked(new Vector2(2.6f, 0f), Radius, Height), "A mountain above the ground must block.");
        TestRunner.AssertNear(world.GroundHeight(new Vector2(10f, 0f)), -0.5f, 1e-5f, "Mountains are not ground");
    }

    private static void ElevatedCollision()
    {
        var onHill = new AxisAlignedBox(new Vector3(1f, 6f, -1f), new Vector3(2f, 7f, 1f));
        var underHill = new AxisAlignedBox(new Vector3(-2f, 0f, -1f), new Vector3(-1f, 4f, 1f));
        var world = new CollisionWorld([onHill, underHill], terrain: Sheet(20f, (_, _) => 5f));
        TestRunner.AssertTrue(world.IsBlocked(new Vector2(1.5f, 0f), Radius, Height), "A wall at chest height on the hill must block.");
        TestRunner.AssertTrue(!world.IsBlocked(new Vector2(-1.5f, 0f), Radius, Height), "A box buried in the hill must not block.");
    }

    private static void QueriesDoNotAllocate()
    {
        CollisionWorld world = new OutpostSession(Outpost.Value).CollisionWorld;
        _ = world.IsBlocked(Vector2.Zero, Radius, Height);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            _ = world.ResolveHorizontalMovement(new Vector2(i * 0.03f, 20f), new Vector2(0.05f, 0.05f), Radius, Height);
        }

        TestRunner.AssertTrue(GC.GetAllocatedBytesForCurrentThread() == before, "Movement on terrain allocated memory.");
    }

    private static void WalkThroughThePass()
    {
        var session = new OutpostSession(Outpost.Value);
        float previous = session.BuildRenderFrame().Camera.WorldPosition.Y;
        for (int step = 0; step < 600; step++)
        {
            // Straight south, then along the bend of the road.
            float side = session.Player.Position.Y > 30f ? -0.25f : 0f;
            session.StepSimulation(new Dustline.Engine.Input.MovementInputState(new Vector2(-side, -1f), 0f), 1f / 60f);
            Vector3 eye = session.BuildRenderFrame().Camera.WorldPosition;
            TestRunner.AssertNear(eye.Y,
                session.CollisionWorld.GroundHeight(session.Player.Position) + PlayerMovementSettings.Default.EyeHeightMeters,
                1e-4f, "Eye height over the ground");
            TestRunner.AssertTrue(MathF.Abs(eye.Y - previous) < 0.1f, $"The camera jumped at {session.Player.Position}.");
            previous = eye.Y;
        }

        TestRunner.AssertTrue(session.Player.Position.Y is > 40.9f and <= 41f, $"Expected the roadblock at z = 41, stopped at {session.Player.Position}.");
        TestRunner.AssertTrue(previous > 4f, "The pass climbs out of the compound.");
    }

    private static void ReachableAreaIsSound()
    {
        const float cell = 0.5f;
        CollisionWorld world = new OutpostSession(Outpost.Value).CollisionWorld;
        TerrainSurface mountains = OutpostAssets.IndexMountains(Outpost.Value);
        var seen = new HashSet<(int X, int Z)> { (0, 52) };
        var open = new Queue<(int X, int Z)>(seen);
        while (open.TryDequeue(out var at))
        {
            Vector2 from = new Vector2(at.X, at.Z) * cell;
            float ground = world.GroundHeight(from);
            TestRunner.AssertTrue(MathF.Abs(from.X) <= 41f && MathF.Abs(from.Y) <= 41f && ground < 6f
                && mountains.HeightAt(from) <= ground, $"The player got out to {from} at {ground} m.");
            foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                Vector2 to = from;
                for (int i = 0; i < 8; i++)
                {
                    to = world.ResolveHorizontalMovement(to, new Vector2(dx, dz) * (cell / 8f), Radius, Height);
                }

                var next = (at.X + dx, at.Z + dz);
                if (Vector2.Distance(to, new Vector2(next.Item1, next.Item2) * cell) < 0.01f && seen.Add(next))
                {
                    open.Enqueue(next);
                }
            }
        }

        bool Reaches(float x, float z) => seen.Contains(((int)(x / cell), (int)(z / cell)));
        TestRunner.AssertTrue(Reaches(-13f, 6f) && Reaches(-13f, -12f) && Reaches(17f, -20f), "All three lit rooms must be open to the player.");
    }

    private static void MountainsAreClosed()
    {
        TerrainSurface mountains = OutpostAssets.IndexMountains(Outpost.Value);
        TerrainSurface ground = OutpostAssets.IndexGround(Outpost.Value);
        for (float along = -30f; along <= 30f; along += 0.5f)
        {
            foreach (Vector2 wall in new Vector2[] { new(along, 30f), new(along, -30f), new(30f, along), new(-30f, along) })
            {
                TestRunner.AssertTrue(!(mountains.HeightAt(wall) > ground.HeightAt(wall)), $"A mountain spills over the wall at {wall}.");
            }
        }

        foreach (ModelPrimitivePart ridge in Outpost.Value.StaticGeometry.SelectMany(g => g.Model.LodLevels[0].Parts)
            .Where(part => part.Material.Name == "ridge"))
        {
            // Every open edge of the sheet has to lie under the sand. Shared edges appear in two triangles.
            var edges = new Dictionary<(Vector3, Vector3), int>();
            ReadOnlySpan<uint> indices = ridge.Indices;
            for (int i = 0; i < indices.Length; i++)
            {
                Vector3 a = ridge.Vertices[(int)indices[i]].Position;
                Vector3 b = ridge.Vertices[(int)indices[i % 3 == 2 ? i - 2 : i + 1]].Position;
                var key = (a.X, a.Y, a.Z).CompareTo((b.X, b.Y, b.Z)) < 0 ? (a, b) : (b, a);
                edges[key] = edges.GetValueOrDefault(key) + 1;
            }

            foreach (Vector3 end in edges.Where(edge => edge.Value == 1).Select(edge => edge.Key.Item1))
            {
                TestRunner.AssertTrue(end.Y < ground.HeightAt(new Vector2(end.X, end.Z)), $"{ridge.Name} is open above the ground at {end}.");
            }
        }
    }

    private static void VegetationPlacement()
    {
        LevelData level = Outpost.Value;
        PropPlacement[] placed = [.. OutpostAssets.PlaceProps(level)];
        PropPlacement[] grass = [.. placed.Where(prop => prop.ModelId == "grass_bermuda_01")];
        TestRunner.AssertTrue(grass.Length is > 200 and < 520, $"Expected some grass to be dropped, {grass.Length} of 520 left.");
        foreach (PropPlacement tuft in grass)
        {
            var at = new Vector2(tuft.Position.X, tuft.Position.Z);
            TestRunner.AssertTrue(level.Environment.DistanceToRoadEdge(at) > 0f, $"Grass grows on the road at {at}.");
            TestRunner.AssertTrue(!level.Environment.Rooms.Any(room => room.Max[1] > 0f && at.X > room.Min[0] && at.X < room.Max[0]
                && at.Y > room.Min[2] && at.Y < room.Max[2]), $"Grass grows indoors at {at}.");
        }

        TestRunner.AssertTrue(placed.Count(prop => prop.ModelId == "old_military_crate") == 23, "Only plants and stones may be dropped.");
        TestRunner.AssertTrue(placed.Count(prop => prop.ModelId == "concrete_road_barrier") == 11, "The roadblock adds three barriers.");
    }

    private static void EnvironmentValidation()
    {
        TestRunner.AssertTrue(Vector3.Distance(Outpost.Value.Environment.SunDirection, SceneFrameConstants.DefaultSunDirection) < 0.002f,
            "The map's sun must match the approved light.");

        string path = Path.GetTempFileName();
        try
        {
            void Rejects(string json, string field)
            {
                File.WriteAllText(path, json);
                var error = TestRunner.AssertThrows<ConfigurationValidationException>(() => LevelEnvironment.Load(path), json);
                TestRunner.AssertTrue(error.Message.Contains(field), $"Expected the message to name {field}: {error.Message}");
            }

            Rejects("""{ "sunElevationDegrees": -10 }""", "SunElevationDegrees");
            Rejects("""{ "roads": [{ "halfWidthMeters": 2, "points": [[0, 0]] }] }""", "Roads");
            Rejects("""{ "roads": [{ "halfWidthMeters": 2, "points": [[1, 1], [1, 1]] }] }""", "Roads");
            Rejects("""{ "rooms": [{ "min": [5, 0, 0], "max": [1, 3, 4], "lamps": [[2, 2, 2]] }] }""", "Rooms");
            Rejects("""{ "props": [{ "modelId": "crate", "x": 0, "z": 0, "scale": 0, "yawDegrees": 0 }] }""", "Props");
        }
        finally
        {
            File.Delete(path);
        }
    }
}
