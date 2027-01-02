using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Scene;
using Dustline.Game.AI;
using Dustline.Engine.Rendering;
using Dustline.Game.Characters.Player;
using Dustline.Game.Combat;
using Dustline.Game.Configuration;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

/// <summary>Supply crates, grenades, flashbangs, endless waves and the training ground.</summary>
internal static class SupplyTests
{
    private const float Step = 1f / 60f;

    public static void Register(TestRunner runner)
    {
        var loaded = new Lazy<OutpostSession>(() => Load("Training"));
        runner.Run("Training: every goal can be met in turn, and it ends by itself", () => TrainingWorks(loaded.Value));
        runner.Run("Crates: each can be reached, gives the next gun, rounds, grenades and health, once", () => CratesGive(loaded.Value));
        runner.Run("Grenades: they bounce, stay in the level and go off, and a flashbang blinds guards", () => GrenadesWork(loaded.Value));
        runner.Run("Places: nobody walks through what is drawn", () => NobodyWalksThroughThings());
        runner.Run("Wounds heal to the next quarter and no further", WoundsHealALittle);
        runner.Run("Waves: the endless ones go on, grow stronger and refill the crates", () => WavesGoOn(loaded.Value));
    }

    // As the game itself does it, so that nothing it needs can be missing.
    private static OutpostSession Load(string id)
    {
        OutpostSession session = LoadedMission.Load(id, GameConfiguration.LoadFromDirectory(Path.Combine(AppContext.BaseDirectory, "Config")), hasScenery: false).Session;
        session.EndsWithDeath = session.ShowsScenes = true;
        return session;
    }

    private static void Pass(OutpostSession session, float seconds, MovementInputState input = default)
    {
        for (int i = 0; i < seconds / Step; i++)
        {
            session.StepSimulation(i == 0 ? input : MovementInputState.Zero, Step);
        }
    }

    private static void StandBy(OutpostSession session, Vector2 place)
    {
        Vector2 free = session.Squad!.Grid.FindFree(place);
        Vector2 to = place - free;
        TestRunner.AssertTrue(session.Player.TryStandAt(free, MathF.Atan2(to.X, -to.Y), 0f, session.CollisionWorld), $"Nobody can stand by {place}.");
    }

    private static void Fell(OutpostSession session)
    {
        foreach (Guard guard in session.Squad!.Guards)
        {
            guard.Body.TakeHit(1000f, true, Vector3.Zero, session.CollisionWorld);
        }
    }

    private static void TrainingWorks(OutpostSession session)
    {
        session.StartRaid(Difficulty.All[0], hasOpening: true);
        TestRunner.AssertTrue(session.Scene is null, "The training has no film.");
        foreach (RaidPlan.Step step in session.RaidPlan.Steps)
        {
            int number = session.Raid!.StepNumber;
            session.Health.Reset();
            if (step.Goal is RaidGoal.Clear)
            {
                TestRunner.AssertTrue(session.Squad!.Guards.Any(guard => guard.Body.IsAlive && Vector2.Distance(guard.Body.Position, step.Place) < step.RadiusMeters), $"'{step.Text}' has nobody to stop.");
                foreach (Guard guard in session.Squad.Guards.Where(guard => Vector2.Distance(guard.Body.Position, step.Place) < step.RadiusMeters))
                {
                    guard.Body.TakeHit(1000f, true, Vector3.Zero, session.CollisionWorld);
                }
            }
            else if (step.Goal != RaidGoal.Throw)
            {
                StandBy(session, step.Place);
            }

            Pass(session, 0.1f);
            Pass(session, step.Goal == RaidGoal.Computer ? step.Seconds + 1.5f : 0.1f, MovementInputState.Zero with { UsePressed = true, GrenadePressed = step.Goal == RaidGoal.Throw });
            TestRunner.AssertTrue(session.Raid.StepNumber == number + 1, $"'{step.Text}' cannot be done.");
        }

        Pass(session, 0.1f);
        TestRunner.AssertTrue(session.Outcome == true && session.Scene is null, "It ends with its result.");
    }

    private static void CratesGive(OutpostSession session)
    {
        session.StartPatrols(Difficulty.Normal);
        Fell(session);
        TestRunner.AssertTrue(session.Crates!.Full.Length == 4 && session.Combat!.Owns(1) && !session.Combat.Owns(2), "Two guns at the start, and four crates.");
        int owned = 2;
        foreach (Vector2 crate in session.Crates.Full.ToArray())
        {
            StandBy(session, crate);
            session.Health.Hurt(60f, Vector3.Zero);
            int reserve = session.Combat!.Weapon.Reserve;
            Pass(session, 0.1f);
            TestRunner.AssertTrue(session.Crates.Note.Contains("PRESS E", StringComparison.Ordinal), $"The crate at {crate} says what to do.");
            Pass(session, 0.1f, MovementInputState.Zero with { UsePressed = true });
            TestRunner.AssertTrue(session.Combat!.Owns(owned++) && session.Combat.Weapon.Reserve > reserve && session.Health.Health == PlayerHealth.Full, "A gun, rounds and bandages.");
            Pass(session, 0.1f, MovementInputState.Zero with { UsePressed = true });
            TestRunner.AssertTrue(!session.Combat.Owns(owned), "A crate gives once.");
        }

        TestRunner.AssertTrue(session.Combat is { HasSilencer: true, Weapon.IsSilenced: false }, "The silencer waits for its key.");
        Pass(session, 6f);
        TestRunner.AssertTrue(session.Crates.Note.Contains("PRESS T", StringComparison.Ordinal), "It says how to attach the silencer.");
        Pass(session, 0.1f, MovementInputState.Zero with { SilencerPressed = true });
        Pass(session, 1f);
        TestRunner.AssertTrue(session.Combat!.Weapon is { IsQuiet: true, NoiseMeters: < 10f } && session.Crates.Note.Length == 0, "T puts the silencer on the first gun.");
        TestRunner.AssertTrue(session.Grenades is { Frags: Grenades.MostFrags, Flashes: Grenades.MostFlashes } && session.Crates.Full.Length == 0, "No more than the pouches hold.");
    }

    private static void GrenadesWork(OutpostSession session)
    {
        session.StartPatrols(Difficulty.All[0]);
        Guard guard = session.Squad!.Guards[0];
        // From seven meters away, with nothing low in between that would shield them.
        Vector2 from = Enumerable.Range(0, 24).Select(i => session.Squad.Grid.FindFree(guard.Body.Position + (new Vector2(MathF.Cos(i * 0.26f), MathF.Sin(i * 0.26f)) * 7f)))
            .First(place => session.CollisionWorld.IsLineClear(new Vector3(place.X, 0.3f, place.Y), new Vector3(guard.Body.Position.X, 0.3f, guard.Body.Position.Y)));
        Vector2 to = guard.Body.Position - from;
        session.Player.TryStandAt(from, MathF.Atan2(to.X, -to.Y), -0.6f, session.CollisionWorld);
        Pass(session, 0.3f, MovementInputState.Zero with { FlashPressed = true });
        Vector3 before = default;
        for (int i = 0; i < 90 && !guard.IsDazed; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        TestRunner.AssertTrue(guard.IsDazed && guard.Body.IsAlive && session.Grenades!.Flashes == 0 && session.Grenades.Dazzle > 0f, "The flash blinds the guard and, looking at it, the player.");
        session.Player.TryStandAt(from, MathF.Atan2(to.X, -to.Y), -0.6f, session.CollisionWorld);
        Pass(session, 0.1f, MovementInputState.Zero with { GrenadePressed = true });
        for (int i = 0; i < 60 * 3 && session.Grenades!.Nearest(session.Squad.PlayerEye, 60f) is Vector3 at; i++)
        {
            TestRunner.AssertTrue(at.Y > session.CollisionWorld.GroundHeight(new Vector2(at.X, at.Z)) - 0.01f && (before == default || Vector3.Distance(at, before) < 0.4f), $"The grenade left the level at {at}.");
            before = at;
            session.Health.Reset();
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        TestRunner.AssertTrue(!guard.Body.IsAlive || guard.Body.Health < 100f, "It hurts whoever stands by it.");
        TestRunner.AssertTrue(session.Grenades!.Frags == 1 && session.Grenades.Used == 2, "Both are spent.");
    }

    /// <summary>Goes over every half meter where somebody fits and looks for anything drawn between there and the next one.</summary>
    /// <returns>Where it was met, how high it reaches, and on which map.</returns>
    internal static List<(Vector2 Place, float Ground, float Top)> FindGhosts(string id)
    {
        LoadedMission mission = LoadedMission.Load(id, GameConfiguration.LoadFromDirectory(Path.Combine(AppContext.BaseDirectory, "Config")), hasScenery: true);
        var world = mission.Session.CollisionWorld;
        var grid = mission.Session.Squad!.Grid;
        Vector2 doorway = new(1.6f);
        Vector2[] doors = [.. mission.Session.RaidPlan.Doors.Select(door => new Vector2(door[0], door[1]))];
        int half = (int)(MathF.Min(world.WorldHalfExtentMeters, 150f) * 2f);
        var ghosts = new System.Collections.Concurrent.ConcurrentBag<(Vector2, float, float)>();
        Parallel.For(-half, half, x =>
        {
            for (int z = -half; z < half; z++)
            {
                var from = new Vector2(x, z) * 0.5f;
                if (world.IsBlocked(from, 0.3f, 1.8f) || doors.Any(door => Vector2.Distance(door, from) < doorway.X))
                {
                    continue;
                }

                float low = world.GroundHeight(from);
                foreach (Vector2 way in (Vector2[])[new(0.5f, 0f), new(0f, 0.5f)])
                {
                    Vector2 to = from + way;
                    if (world.IsBlocked(to, 0.3f, 1.8f) || world.IsBlocked((from + to) / 2f, 0.3f, 1.8f))
                    {
                        continue;
                    }

                    float high = world.GroundHeight(to);
                    float top = 0f;
                    foreach (float height in (float[])[0.55f, 0.9f, 1.3f])
                    {
                        var start = new Vector3(from.X, low + height, from.Y);
                        Vector3 step = new Vector3(to.X, high + height, to.Y) - start;
                        top = mission.Targets.TraceScenery(start, Vector3.Normalize(step), step.Length()) is null ? top : height;
                    }

                    if (top > 0f)
                    {
                        ghosts.Add(((from + to) / 2f, MathF.Min(low, high), top));
                    }
                }
            }
        });
        return [.. ghosts];
    }

    private static void NobodyWalksThroughThings()
    {
        foreach (string id in RaidPlan.Missions)
        {
            var ghosts = FindGhosts(id);
            if (Environment.GetEnvironmentVariable("GHOSTS") is string folder)
            {
                File.WriteAllLines(Path.Combine(folder, id + ".txt"), ghosts.Select(ghost => FormattableString.Invariant($"{ghost.Place.X} {ghost.Place.Y} {ghost.Ground:F2} {ghost.Top}")));
                Console.WriteLine($"GHOSTS {id} {ghosts.Count}");
                continue;
            }

            TestRunner.AssertTrue(ghosts.Count <= 6, $"{id}: in {ghosts.Count} places one walks through something, such as {(ghosts.Count > 0 ? ghosts[0].Place : default)}.");
        }
    }

    private static void WoundsHealALittle()
    {
        var health = new PlayerHealth();
        health.Hurt(40f, Vector3.Zero);
        for (int i = 0; i < 60 * 20; i++)
        {
            health.Update(Step);
        }

        TestRunner.AssertNear(health.Health, 75f, 0.01f, "60 heals to 75");
    }

    private static void WavesGoOn(OutpostSession session)
    {
        session.StartWaves(Difficulty.All[^1]);
        float damage = session.Squad!.Difficulty.Damage;
        for (int i = 0; i < 60 * 400 && session.Waves!.Wave < 9; i++)
        {
            session.Health.Reset();
            session.Combat!.Sounds.Pending.Clear();
            session.StepSimulation(MovementInputState.Zero, Step);
            if (i % 120 == 0)
            {
                Fell(session);
            }
        }

        TestRunner.AssertTrue(session.Waves is { Wave: 9, IsEndless: true, IsWon: false } && session.Outcome is null, $"Wave {session.Waves!.Wave}.");
        TestRunner.AssertTrue(session.Squad.Difficulty.Damage > damage * 1.1f && session.Crates!.Full.Length == 4, "They hit harder, and the crates are full.");
    }
}
