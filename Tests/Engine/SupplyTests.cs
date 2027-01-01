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
        runner.Run("Wounds heal to the next quarter and no further", WoundsHealALittle);
        runner.Run("Waves: the endless ones go on, grow stronger and refill the crates", () => WavesGoOn(loaded.Value));
    }

    private static OutpostSession Load(string id)
    {
        LevelData level = OutpostAssets.LoadLevel(OutpostAssets.Root, id);
        OutpostCharacters characters = OutpostCharacters.Load(OutpostAssets.Root, id);
        var targets = new ShotTargets(characters.Soldiers);
        foreach (ModelInstances instances in level.StaticGeometry)
        {
            targets.AddScenery(instances);
        }

        PlayerCombat combat = PlayerCombat.LoadRack(OutpostAssets.Root, characters.Models, targets);
        SetPieces pieces = SetPieces.Load(OutpostAssets.Root, level, characters.Models);
        float[] start = RaidPlan.Load(OutpostAssets.Root, id).Start;
        return new OutpostSession(level, spawnPosition: new Vector2(start[0], start[1]), soldiers: characters.Soldiers, combat: combat, pieces: pieces) { EndsWithDeath = true, ShowsScenes = true };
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
        TestRunner.AssertTrue(session.Crates!.Full.Length == 3 && session.Combat!.Owns(1) && !session.Combat.Owns(2), "Two guns at the start, and three crates.");
        int owned = 2;
        foreach (Vector2 crate in session.Crates.Full.ToArray())
        {
            StandBy(session, crate);
            session.Health.Hurt(60f, Vector3.Zero);
            int reserve = session.Combat.Weapon.Reserve;
            Pass(session, 0.1f);
            TestRunner.AssertTrue(session.Crates.Note.Contains("PRESS E", StringComparison.Ordinal), $"The crate at {crate} says what to do.");
            Pass(session, 0.1f, MovementInputState.Zero with { UsePressed = true });
            TestRunner.AssertTrue(session.Combat.Owns(owned++) && session.Combat.Weapon.Reserve > reserve && session.Health.Health == PlayerHealth.Full, "A gun, rounds and bandages.");
            Pass(session, 0.1f, MovementInputState.Zero with { UsePressed = true });
            TestRunner.AssertTrue(!session.Combat.Owns(owned), "A crate gives once.");
        }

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
        TestRunner.AssertTrue(session.Squad.Difficulty.Damage > damage * 1.1f && session.Crates!.Full.Length == 3, "They hit harder, and the crates are full.");
    }
}
