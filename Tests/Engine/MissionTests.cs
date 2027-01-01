using System.Diagnostics;
using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Mathematics;
using Dustline.Engine.Navigation;
using Dustline.Engine.Physics;
using Dustline.Game.AI;
using Dustline.Game.Combat;
using Dustline.Game.Configuration;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

/// <summary>Missions 2 to 5: whether each can be walked, seen, heard and won.</summary>
internal static class MissionTests
{
    private const float Step = 1f / 60f;

    /// <summary>The tests of one mission.</summary>
    /// <param name="number">Counted from 1.</param>
    public static Action<TestRunner> Of(int number) => runner =>
    {
        string id = RaidPlan.Missions[number - 1];
        var loaded = new Lazy<(OutpostSession Session, SetPieces Pieces, RaidCast Cast)>(() => Load(id));
        runner.Run($"{id}: every goal can be reached on foot, guards and cameras stand free, and nobody sees the start", () => MapIsSound(loaded.Value.Session, loaded.Value.Pieces));
        runner.Run($"{id}: the films cut cleanly, stay over the ground, and every voice is there", () => FilmsAreSound(loaded.Value.Session));
        runner.Run($"{id}: a bot with a steady hand wins it", () => BotWins(loaded.Value.Session));
    };

    private static (OutpostSession, SetPieces, RaidCast) Load(string id)
    {
        LevelDataAndPeople(id, out var level, out OutpostCharacters characters);
        PlayerCombat combat = PlayerCombat.Load(OutpostAssets.Root, "m4a1", characters.Models, new ShotTargets(characters.Soldiers));
        SetPieces pieces = SetPieces.Load(OutpostAssets.Root, level, characters.Models);
        RaidCast cast = RaidCast.Load(OutpostAssets.Root, level, characters, pieces);
        float[] start = RaidPlan.Load(OutpostAssets.Root, id).Start;
        var session = new OutpostSession(level, spawnPosition: new Vector2(start[0], start[1]), soldiers: characters.Soldiers, combat: combat, pieces: pieces, cast: cast,
            spawnYawRadians: float.DegreesToRadians(start[2])) { EndsWithDeath = true };
        session.StartRaid(Difficulty.Normal);
        return (session, pieces, cast);
    }

    private static void LevelDataAndPeople(string id, out Dustline.Engine.Scene.LevelData level, out OutpostCharacters characters)
    {
        level = OutpostAssets.LoadLevel(OutpostAssets.Root, id);
        characters = OutpostCharacters.Load(OutpostAssets.Root, id);
    }

    /// <summary>A free place from where a step can be finished: near enough, with a clear view of it.</summary>
    private static Vector2? PlaceFor(OutpostSession session, RaidPlan.Step step)
    {
        NavigationGrid grid = session.Squad!.Grid;
        CollisionWorld world = session.CollisionWorld;
        float from = step.Goal switch { RaidGoal.Photograph => 5f, RaidGoal.Destroy => 2.4f, RaidGoal.Board => 2.5f, _ => 0f };
        float to = step.Goal is RaidGoal.Hold ? 12f : step.RadiusMeters * 0.92f;
        for (float away = from; away <= to; away += 0.35f)
        {
            for (int i = 0; i < 24; i++)
            {
                Vector2 at = step.Place + (new Vector2(MathF.Cos(i * MathF.Tau / 24f), MathF.Sin(i * MathF.Tau / 24f)) * away);
                if (grid.IsBlocked(at) || (step.Goal == RaidGoal.Photograph && !world.IsLineClear(new Vector3(at.X, world.GroundHeight(at) + 1.6f, at.Y),
                    new Vector3(step.Place.X, world.GroundHeight(step.Place) + 1.1f, step.Place.Y))))
                {
                    continue;
                }

                return at;
            }
        }

        return null;
    }

    private static void MapIsSound(OutpostSession session, SetPieces pieces)
    {
        NavigationGrid grid = session.Squad!.Grid;
        RaidPlan plan = session.RaidPlan;
        var wrong = new List<string>();
        var corners = new List<Vector2>();
        Vector2 at = session.Player.Position;
        if (session.CollisionWorld.IsBlocked(at, 0.35f, 1.8f))
        {
            wrong.Add($"the start {at} is blocked");
        }

        float total = 0f;
        foreach (RaidPlan.Step step in plan.Steps)
        {
            if (PlaceFor(session, step) is not Vector2 place)
            {
                wrong.Add($"nobody can stand at '{step.Text}'");
                continue;
            }

            grid.FindRoute(at, place, corners);
            if (corners.Count == 0 || Vector2.Distance(corners[^1], place) > 1f)
            {
                wrong.Add($"no way from {at} to '{step.Text}' at {place}, only to {(corners.Count > 0 ? corners[^1] : at)}");
                continue;
            }

            foreach (Vector2 corner in corners)
            {
                total += Vector2.Distance(at, corner);
                at = corner;
            }
        }

        foreach (Dustline.Engine.Scene.PropPlacement rock in session.Level.Props.Where(prop => prop.ModelId is "crag" or "stone"))
        {
            var middle = new Vector2(rock.Position.X, rock.Position.Z);
            if (MathF.Max(MathF.Abs(middle.X), MathF.Abs(middle.Y)) < session.CollisionWorld.WorldHalfExtentMeters - 2f && !session.CollisionWorld.IsBlocked(middle, 0.3f, 1.8f))
            {
                wrong.Add($"the {rock.ModelId} at {middle} can be walked through");
                break;
            }
        }

        foreach (float[] post in plan.Reinforcements)
        {
            var from = new Vector2(post[0], post[1]);
            RaidPlan.Step near = plan.Steps.Where(step => step.Calls > 0 || step.Goal == RaidGoal.Hold).MinBy(step => Vector2.Distance(step.Place, from))!;
            grid.FindRoute(from, PlaceFor(session, near) ?? near.Place, corners);
            if (grid.IsBlocked(from) || corners.Count == 0 || Vector2.Distance(corners[^1], near.Place) > 6f)
            {
                wrong.Add($"reinforcements cannot come from {from}");
            }
        }

        foreach (float[] post in plan.Crates)
        {
            var crate = new Vector2(post[0], post[1]);
            Vector2 beside = grid.FindFree(crate);
            grid.FindRoute(session.Player.Position, beside, corners);
            if (Vector2.Distance(crate, beside) > SupplyCrates.ReachMeters - 0.3f || corners.Count == 0 || Vector2.Distance(corners[^1], beside) > 1f)
            {
                wrong.Add($"the crate at {crate} cannot be opened from {beside}");
            }
        }

        foreach (float[] post in plan.Computers)
        {
            int there = session.CollisionWorld.Boxes.Count(box => box.Min.X < post[0] + 0.5f && box.Max.X > post[0] - 0.5f && box.Min.Z < post[1] + 0.5f && box.Max.Z > post[1] - 0.5f);
            if (there != 1)
            {
                wrong.Add($"{there} things stand where the computer at {post[0]}, {post[1]} is");
            }
        }

        foreach (Guard guard in session.Squad.Guards.Where(guard => guard.Body.IsPresent))
        {
            if (session.CollisionWorld.IsBlocked(guard.Body.Position, 0.3f, 1.8f))
            {
                wrong.Add($"a guard stands inside something at {guard.Body.Position}, {grid.FindFree(guard.Body.Position)} is free");
            }

            if (Vector2.Distance(guard.Body.Position, session.Player.Position) < 24f)
            {
                wrong.Add($"a guard waits at {guard.Body.Position}, too near the start");
            }
        }

        foreach ((Vector3 place, _, _) in pieces.Cameras.All)
        {
            if (Vector3.Distance(place, session.Squad.PlayerEye) < 30f)
            {
                wrong.Add($"the camera at {place} is too near the start");
            }
        }

        TestRunner.AssertTrue(wrong.Count == 0, string.Join("; ", wrong) + ".");
        Console.WriteLine($"       {total:F0} m on foot, {session.Squad.Guards.Count(guard => guard.Body.IsPresent)} guards, {session.CollisionWorld.Boxes.Count} boxes");
        TestRunner.AssertTrue(total > 120f, $"The goals lie apart: {total:F0} m on foot.");
    }

    private static void FilmsAreSound(OutpostSession session)
    {
        RaidPlan plan = session.RaidPlan;
        var before = new Vector3(1000f);
        foreach (RaidPlan.Shot shot in plan.Headquarters!.Shots)
        {
            var from = new Vector3(shot.From[0], shot.From[1], shot.From[2]);
            TestRunner.AssertTrue(Vector3.Distance(before, from) > 1f && shot.Seconds > shot.Line!.Seconds, $"The picture of '{shot.Line!.Words}' does not cut cleanly.");
            before = from + (new Vector3(shot.Slide[0], shot.Slide[1], shot.Slide[2]) * shot.Seconds);
        }

        foreach (RaidPlan.Shot shot in plan.Opening)
        {
            foreach (float seconds in (float[])[0f, shot.Seconds])
            {
                var at = new Vector3(shot.From[0], shot.From[1], shot.From[2]) + (new Vector3(shot.Slide[0], shot.Slide[1], shot.Slide[2]) * seconds);
                TestRunner.AssertTrue(at.Y > session.CollisionWorld.GroundHeight(new Vector2(at.X, at.Z)) + 0.5f, $"The camera at {at} is in the ground.");
            }
        }

        IEnumerable<RaidPlan.RadioLine> lines = [.. plan.Headquarters.Shots.Select(shot => shot.Line!), .. plan.Radio, plan.ClosingLine!, .. plan.Steps.SelectMany(step => step.Radio ?? [])];
        foreach (RaidPlan.RadioLine line in lines)
        {
            TestRunner.AssertTrue(File.Exists(Path.Combine(OutpostAssets.Root, "Audio", line.Voice + ".ogg")), $"{line.Voice} is missing.");
        }

        // The whole way in, once.
        session.ShowsScenes = true;
        session.StartRaid(Difficulty.Normal, hasOpening: true);
        for (int i = 0; i < 60 * 90 && session.Scene is not null; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
            var camera = session.BuildRenderFrame().Camera.WorldPosition;
            TestRunner.AssertTrue(session.Scene is null || session.Scene.IsInBriefing || camera.Y > session.CollisionWorld.GroundHeight(new Vector2(camera.X, camera.Z)) + 0.2f, $"The film looks out of the ground at {camera}.");
        }

        TestRunner.AssertTrue(session.Scene is null, "The way in ends.");
        session.ShowsScenes = false;
    }

    // Walks the shortest way, shoots whoever is in sight, and does what the screen asks for.
    private static void BotWins(OutpostSession session)
    {
        session.StartRaid(Difficulty.Normal);
        NavigationGrid grid = session.Squad!.Grid;
        RaidPlan plan = session.RaidPlan;
        Vector2[] places = [.. plan.Steps.Select(step => PlaceFor(session, step) ?? step.Place)];
        var route = new List<Vector2>();
        var dice = new Random(4);
        float reaction = 0f;
        float patience = 4f;
        float isMoving = 0f;
        float stuck = 0f;
        float isAside = 0f;
        var times = new float[plan.Steps.Length];
        var clock = new Stopwatch();
        var slow = new List<double>();
        int attackers = 0;
        int steps = 0;
        for (int i = 0; i < 60 * 60 * 14 && session.Outcome is null; i++)
        {
            int number = session.Raid!.StepNumber;
            RaidPlan.Step step = session.Raid.Current!;
            Vector2 at = session.Player.Position;
            Vector3 eye = session.Combat!.CreateCamera(session.Player, session.CollisionWorld, session.HorizontalFocalScale).WorldPosition;
            Guard? target = session.Raid.Work is not null ? null : session.Squad.Guards.Where(guard => guard.Body.IsAlive && Vector2.Distance(guard.Body.Position, at) < 45f
                && session.CollisionWorld.IsLineClear(eye, guard.Body.Feet + new Vector3(0f, 1.25f, 0f))).MinBy(guard => Vector2.Distance(guard.Body.Position, at));
            // Whoever kneels behind cover cannot be hit from here, so after a while it walks on.
            patience = target is null ? MathF.Min(4f, patience + (Step * 2f)) : patience - Step;
            target = patience < 0f || isMoving > 0f ? null : target;
            isMoving = patience < 0f ? 1.5f : isMoving - Step;
            patience = patience < 0f ? 4f : patience;
            // A human needs a moment before every new target.
            reaction = target is null ? 0.35f : reaction - Step;

            // From a burning charge back to where the last goal was.
            Vector2 goal = session.Raid.Note.Length > 0 ? step.Place + (Vector2.Normalize(plan.Steps[Math.Max(0, number - 2)].Place - step.Place + new Vector2(0.01f)) * 18f) : places[number];
            if (i % 10 == 0 || route.Count == 0)
            {
                grid.FindRoute(at, grid.FindFree(goal), route);
            }

            while (route.Count > 1 && Vector2.Distance(at, route[0]) < 0.4f)
            {
                route.RemoveAt(0);
            }

            Vector2 way = route.Count > 0 && Vector2.Distance(at, route[^1]) > 0.4f ? Vector2.Normalize(route[0] - at) : Vector2.Zero;
            Vector3 look = target is not null ? target.Body.Feet + new Vector3(0f, 1.25f, 0f)
                : way == Vector2.Zero || session.Raid.Prompt.Length > 0 ? new Vector3(step.Place.X, session.CollisionWorld.GroundHeight(step.Place) + 1.1f, step.Place.Y)
                : new Vector3(at.X + way.X, eye.Y, at.Y + way.Y);
            Vector3 to = look - eye;
            float yaw = MathF.IEEERemainder(MathF.Atan2(to.X, -to.Z) - session.Player.YawRadians, MathF.Tau);
            float pitch = MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length()) - session.Player.PitchRadians;
            const float turn = 0.12f;
            bool isOn = MathF.Abs(yaw) < 0.02f && MathF.Abs(pitch) < 0.03f;
            bool shoots = target is not null && isOn && reaction <= 0f && !session.Combat.Weapon.IsReloading;
            Vector2 walk = target is null ? way : Vector2.Zero;
            // At the corner of a table it steps aside, as anybody would.
            stuck = walk != Vector2.Zero && session.Player.Speed < 0.3f ? stuck + Step : MathF.Max(0f, stuck - Step);
            if (stuck > 0.5f || isAside > 0f)
            {
                isAside = isAside > 0f ? isAside - Step : 0.5f;
                stuck = isAside > 0f ? 0f : stuck;
                walk = new Vector2(-way.Y, way.X) * ((i / 200) % 2 == 0 ? 1f : -1f);
            }

            var input = new MovementInputState(new Vector2(Vector2.Dot(walk, PlanarOrientation.GetRight(session.Player.YawRadians)), Vector2.Dot(walk, session.Player.Forward)), Math.Clamp(yaw, -turn, turn))
            {
                PitchDeltaRadians = Math.Clamp(pitch, -turn, turn),
                Fire = shoots && i % 12 < 6,
                FirePressed = shoots && i % 12 == 0,
                Aim = target is not null,
                ReloadPressed = session.Combat.Weapon.Magazine == 0 || (target is null && session.Combat.Weapon.Magazine < 12),
                UsePressed = session.Raid.Prompt.Length > 0 && target is null && dice.Next(20) == 0
            };
            session.Combat.Sounds.Pending.Clear();
            clock.Restart();
            int kills = session.Combat.Kills;
            session.StepSimulation(input, Step);
            attackers += step.Goal == RaidGoal.Hold ? session.Combat.Kills - kills : 0;
            slow.Add(i < 300 ? 0 : clock.Elapsed.TotalMilliseconds);
            steps++;
            times[Math.Min(times.Length - 1, session.Raid.StepNumber)] = session.PlayedSeconds;
        }

        TestRunner.AssertTrue(session.Outcome == true,
            $"The bot got to '{session.Raid!.Current?.Text}' in {session.PlayedSeconds:F0} s with {session.Combat!.Kills} kills and {session.Health.Health:F0} health at {session.Player.Position}, {session.Squad.Guards.Count(guard => guard.Body.IsAlive)} guards left.");
        TestRunner.AssertTrue(attackers >= 4, $"Only {attackers} attackers came to the last stand.");
        slow.Sort();
        Console.WriteLine($"       the bot needed {session.PlayedSeconds:F0} s, {session.Combat.Kills} kills, {attackers} of them in the last stand; step {slow[slow.Count / 2]:F2} ms, 99 of 100 under {slow[slow.Count * 99 / 100]:F1}, {slow.Count(ms => ms > 5)} over 5 ms, slowest {slow[^1]:F1}");
    }
}
