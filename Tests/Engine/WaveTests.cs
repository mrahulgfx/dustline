using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Game.AI;
using Dustline.Game.Combat;
using Dustline.Game.Configuration;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

internal static class WaveTests
{
    private const float Step = 1f / 60f;

    public static void Register(TestRunner runner)
    {
        runner.Run("Waves: 3, 5, 7, 9 and 9 attackers come from away, are drawn only while there, and the outpost is held", WavesAreFought);
        runner.Run("Waves: attackers find a player who hides, at the approved speeds", AttackersHunt);
        runner.Run("Waves: a death loses the outpost, playing again starts at the first wave, patrols come back", DeathDecides);
        runner.Run("Difficulty changes how many waves come, how guards see and how hard they hit", DifficultyCounts);
    }

    private static OutpostSession NewOutpost()
    {
        // Bodies hold their own state, so every session needs its own.
        OutpostCharacters characters = OutpostCharacters.Load(OutpostAssets.Root);
        PlayerCombat combat = PlayerCombat.Load(OutpostAssets.Root, "m4a1", characters.Models, new ShotTargets(characters.Soldiers));
        return new OutpostSession(OutpostAssets.LoadLevel(), soldiers: characters.Soldiers, combat: combat) { EndsWithDeath = true };
    }

    private static void Run(OutpostSession session, float seconds)
    {
        for (int i = 0; i < seconds / Step; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }
    }

    private static int Present(OutpostSession session) => session.Soldiers.Count(soldier => soldier.IsPresent);

    private static void WavesAreFought()
    {
        OutpostSession session = NewOutpost();
        TestRunner.AssertTrue(Present(session) == 8, "On patrol there are Kestrel and seven guards, without the reserves.");
        int gunModels = session.Combat!.Models.Count;
        session.StartWaves(Difficulty.Normal);
        TestRunner.AssertTrue(Present(session) == 0 && session.BuildRenderFrame().DynamicModels!.Length == gunModels, "Before the first wave the outpost is empty.");

        int[] expected = [3, 5, 7, 9, 9];
        for (int wave = 1; wave <= expected.Length; wave++)
        {
            float reserve = session.Combat.Weapon.Reserve;
            session.Health.Hurt(30f, Vector3.One);
            for (int i = 0; i < 400 && session.Waves!.Wave < wave; i++)
            {
                session.StepSimulation(MovementInputState.Zero, Step);
            }

            WaveMode waves = session.Waves!;
            Guard[] attackers = [.. session.Squad!.Guards.Where(guard => guard.Body.IsAlive)];
            TestRunner.AssertTrue(waves.Wave == wave && waves.Alive == expected[wave - 1] && attackers.Length == waves.Alive,
                $"Wave {wave} should bring {expected[wave - 1]} attackers, not {attackers.Length}.");
            TestRunner.AssertTrue(attackers.All(guard => guard.Alert == GuardAlert.Fight && guard.Hunts
                && Vector2.Distance(guard.Body.Position, session.Player.Position) > 12.5f), $"Wave {wave} starts too close or does not attack.");
            TestRunner.AssertTrue(attackers.Select(guard => guard.Body.Position).Distinct().Count() == attackers.Length, "Two attackers share a place.");
            TestRunner.AssertTrue(session.BuildRenderFrame().DynamicModels!.Length == gunModels + (3 * attackers.Length), $"Wave {wave} is not drawn.");
            TestRunner.AssertTrue(session.Combat.Weapon.Reserve == reserve + (wave == 1 ? 0 : 60), "Every wave after the first brings 60 rounds.");
            TestRunner.AssertTrue(wave == 1 || session.Health.Health == 100f, "Between waves wounds heal.");
            TestRunner.AssertTrue(waves.Banner.Title == $"WAVE {wave:00}" && waves.Banner.SecondsLeft > 2f, "The wave is announced.");
            foreach (Guard guard in attackers)
            {
                guard.Body.TakeHit(100f, true, Vector3.Zero, session.CollisionWorld);
            }

            Run(session, 0.1f);
            TestRunner.AssertTrue(session.Outcome is null, "The last one gets time to fall.");
        }

        Run(session, 2f);
        TestRunner.AssertTrue(session.Outcome == true, "After the last wave the outpost is held.");
        float played = session.PlayedSeconds;
        Run(session, 1f);
        TestRunner.AssertTrue(session.PlayedSeconds == played, "Then the game stands still.");
    }

    private static void AttackersHunt()
    {
        OutpostSession session = NewOutpost();
        session.StartWaves(Difficulty.Normal);
        Run(session, 1f);
        Guard[] attackers = [.. session.Squad!.Guards.Where(guard => guard.Body.IsAlive)];
        float Nearest() => attackers.Min(guard => Vector2.Distance(guard.Body.Position, session.Player.Position));
        float start = Nearest();
        float fastest = 0f;
        bool isFound = false;
        // The gate is out of their sight. Nobody may give up and go home.
        for (int i = 0; i < 60 * 60 && !isFound; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
            fastest = MathF.Max(fastest, attackers.Max(guard => guard.Body.Velocity.Length()));
            isFound = session.Health.Health < 100f;
            TestRunner.AssertTrue(attackers.All(guard => guard.Alert == GuardAlert.Fight), "An attacker gave up.");
        }

        TestRunner.AssertTrue(isFound, $"After a minute nobody had hit the player. The nearest came from {start:F1} to {Nearest():F1} m.");
        TestRunner.AssertTrue(fastest < 3.2f, $"An attacker ran at {fastest:F2} m/s.");
    }

    private static void DeathDecides()
    {
        OutpostSession session = NewOutpost();
        session.StartWaves(Difficulty.Normal);
        Run(session, 1.5f);
        session.Health.Hurt(1000f, Vector3.One);
        Run(session, 1f);
        TestRunner.AssertTrue(session.Outcome is null, "The player gets to fall first.");
        Run(session, 2f);
        TestRunner.AssertTrue(session.Outcome == false, "A death loses the outpost.");

        session.Restart();
        TestRunner.AssertTrue(session.Outcome is null && session.Waves!.Wave == 0 && Present(session) == 0 && session.Health.IsAlive && session.Combat!.Kills == 0,
            "Playing again starts from nothing.");
        Run(session, 1f);
        TestRunner.AssertTrue(session.Waves!.Alive == 3, "The first wave comes again.");

        session.StartPatrols(Difficulty.Normal);
        Run(session, 0.5f);
        TestRunner.AssertTrue(session.Waves is null && Present(session) == 8 && session.Squad!.Guards.Count(guard => guard.Body.IsAlive) == 7
            && session.Squad.Guards.All(guard => guard.Alert == GuardAlert.Calm), "The patrols are back at their posts.");
    }

    private static void DifficultyCounts()
    {
        TestRunner.AssertTrue(Difficulty.All.Select(level => level.Waves).SequenceEqual([3, 5, 7]), "Three, five and seven waves.");
        float DamageOf(Difficulty level)
        {
            OutpostSession session = GuardTests.NewScene([new Vector2(0f, -8f)], 0f);
            session.Squad!.Difficulty = level;
            for (int i = 0; i < 60 * 30; i++)
            {
                session.StepSimulation(MovementInputState.Zero, Step);
                if (session.Health.Health < 100f)
                {
                    return 100f - session.Health.Health;
                }
            }

            throw new InvalidOperationException("A guard eight meters away never hit.");
        }

        TestRunner.AssertNear(DamageOf(Difficulty.All[0]), 5.5f, 0.01f, "Easy damage");
        TestRunner.AssertNear(DamageOf(Difficulty.All[1]), 6.325f, 0.01f, "Normal damage");
        TestRunner.AssertNear(DamageOf(Difficulty.All[2]), 7.425f, 0.01f, "Hard damage");
    }
}
