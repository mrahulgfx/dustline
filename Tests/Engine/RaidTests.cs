using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Navigation;
using Dustline.Engine.Rendering;
using Dustline.Game.AI;
using Dustline.Game.Combat;
using Dustline.Game.Configuration;
using Dustline.Game.UI;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

internal static class RaidTests
{
    private const float Step = 1f / 60f;
    private static readonly MovementInputState Use = MovementInputState.Zero with { UsePressed = true };
    private static readonly Vector2 Crates = new(6f, -10f);
    private static readonly Vector2 Truck = new(9f, 21f);
    private static readonly Vector2 Helicopter = new(13f, -5f);

    public static void Register(TestRunner runner)
    {
        runner.Run("Raid: six steps with the approved words, each within reach of the one before, the truck away from the helicopter", PlanIsSound);
        runner.Run("Raid: every step counts in its turn and only at its place", StepsFollow);
        runner.Run("Raid: the photograph needs a look at the crates", PhotographNeedsView);
        runner.Run("Raid: one charge, seven seconds, and the blast hurts whoever stayed", TruckBlowsUp);
        runner.Run("Raid: the clock waits while the player is away, and more attackers come twice", LastStand);
        runner.Run("Raid: a drum bursts at the second hit, takes its neighbours along and hurts whoever is near", DrumsBurst);
        runner.Run("Raid: a death fails it, a new start and the other modes find everything as it was", StartsAgain);
        runner.Run("Raid: at the helicopter, under fire, steps and pictures allocate nothing", AllocatesNothing);
        runner.Run("Raid: the films show the place and the way home, and nobody is hurt or acts meanwhile", FilmsRun);
        runner.Run("Raid: a bot with a steady hand plays it from the gate to the helicopter", BotFinishes);
        runner.Run("Cameras: they see whoever stands before them, call the guards, and stop when shot or switched off", CamerasWatch);
        runner.Run("Raid: the radio speaks three lines one after the other", RadioSpeaks);
    }

    /// <summary>What changes in the level of the last <see cref="NewRaid"/>.</summary>
    internal static SetPieces Pieces { get; private set; } = null!;

    internal static OutpostSession NewRaid(Difficulty? difficulty = null)
    {
        OutpostCharacters characters = OutpostCharacters.Load(OutpostAssets.Root);
        PlayerCombat combat = PlayerCombat.Load(OutpostAssets.Root, "m4a1", characters.Models, new ShotTargets(characters.Soldiers));
        var level = OutpostAssets.LoadLevel();
        Pieces = SetPieces.Load(OutpostAssets.Root, level, characters.Models);
        var session = new OutpostSession(level, soldiers: characters.Soldiers, combat: combat, pieces: Pieces) { EndsWithDeath = true };
        session.StartRaid(difficulty ?? Difficulty.Normal);
        return session;
    }

    private static void Run(OutpostSession session, float seconds)
    {
        for (int i = 0; i < seconds / Step; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }
    }

    private static void ClearOutpost(OutpostSession session)
    {
        foreach (Guard guard in session.Squad!.Guards.Where(guard => guard.Body.IsAlive))
        {
            guard.Body.TakeHit(1000f, true, Vector3.Zero, session.CollisionWorld);
        }
    }

    private static void Stand(OutpostSession session, Vector2 place, Vector2 lookAt)
    {
        place = session.Squad!.Grid.FindFree(place);
        Vector2 to = lookAt - place;
        TestRunner.AssertTrue(session.Player.TryStandAt(place, MathF.Atan2(to.X, -to.Y), 0f, session.CollisionWorld), $"Nobody can stand at {place}.");
        session.StepSimulation(MovementInputState.Zero, Step);
    }

    // Does what a step asks for, with nobody around to disturb.
    private static void Finish(OutpostSession session)
    {
        RaidPlan.Step step = session.Raid!.Current!;
        int number = session.Raid.StepNumber;
        ClearOutpost(session);
        switch (step.Goal)
        {
            case RaidGoal.Reach:
                Stand(session, step.Place, Vector2.Zero);
                break;
            case RaidGoal.Photograph:
                Stand(session, new Vector2(6f, -5f), step.Place);
                session.StepSimulation(Use, Step);
                break;
            case RaidGoal.Destroy:
                Stand(session, new Vector2(9f, 23.6f), step.Place);
                session.StepSimulation(Use, Step);
                Stand(session, new Vector2(-2f, 0f), step.Place);
                Run(session, step.Seconds + 0.1f);
                break;
            case RaidGoal.Computer:
                Stand(session, step.Place + new Vector2(1.3f, 0f), step.Place);
                session.StepSimulation(Use, Step);
                Run(session, step.Seconds + 1.3f);
                break;
            case RaidGoal.Hold:
                Stand(session, new Vector2(13f, -8f), step.Place);
                for (int i = 0; i < 60 * 60 && session.Raid.StepNumber == number; i++)
                {
                    ClearOutpost(session);
                    session.StepSimulation(MovementInputState.Zero, Step);
                }

                break;
            default:
                Stand(session, step.Place + new Vector2(1.4f, step.Goal == RaidGoal.Board ? -3f : 1.2f), step.Place);
                session.StepSimulation(Use, Step);
                break;
        }

        TestRunner.AssertTrue(session.Raid!.StepNumber == number + 1, $"'{step.Text}' was not finished.");
    }

    private static OutpostSession RaidAt(int number)
    {
        OutpostSession session = NewRaid();
        while (session.Raid!.StepNumber < number)
        {
            Finish(session);
        }

        return session;
    }

    private static void PlanIsSound()
    {
        RaidPlan plan = RaidPlan.Load(OutpostAssets.Root);
        TestRunner.AssertTrue(plan.Steps.Select(step => step.Text).SequenceEqual(
        [
            "INFILTRATE OUTPOST 07", "DISABLE THE SECURITY CAMERAS", "RECOVER THE AIRCRAFT'S CARGO MANIFEST", "PHOTOGRAPH THE UNIDENTIFIED MILITARY EQUIPMENT",
            "DESTROY THE FUEL TRUCK", "REACH THE EXTRACTION POINT", "BOARD THE HELICOPTER"
        ]), "The steps are not the approved ones.");
        TestRunner.AssertTrue(plan.Steps.Select(step => step.Prompt).Where(prompt => prompt.Length > 0).SequenceEqual(
        [
            "PRESS E TO SHUT DOWN THE CAMERAS", "PRESS E TO TAKE THE MANIFEST", "PRESS E TO TAKE THE PHOTOGRAPH", "PRESS E TO PLANT THE CHARGE", "PRESS E TO CLIMB ABOARD"
        ]) && plan.Steps[4] is { Note: "CHARGE SET. GET CLEAR", Seconds: 7f } && plan.Steps[5].Seconds == 50f, "The prompts and times are not the approved ones.");
        TestRunner.AssertTrue(Vector2.Distance(new Vector2(plan.Truck[0], plan.Truck[1]), Helicopter) > 14f, "The truck must not blow up the way home.");

        OutpostSession session = NewRaid();
        NavigationGrid grid = session.Squad!.Grid;
        var corners = new List<Vector2>();
        Vector2 at = session.Player.Position;
        foreach (RaidPlan.Step step in plan.Steps.Where(step => step.Goal != RaidGoal.Photograph))
        {
            // Any side of it will do. Behind the table there is only a gap.
            for (int side = 0; side < 8; side++)
            {
                (float sin, float cos) = MathF.SinCos(side * MathF.PI / 4f);
                Vector2 to = grid.FindFree(step.Place + (new Vector2(cos, sin) * (step.RadiusMeters * 0.8f)));
                grid.FindRoute(at, to, corners);
                if (corners.Count > 0 && Vector2.Distance(corners[^1], step.Place) <= step.RadiusMeters)
                {
                    at = corners[^1];
                    break;
                }
            }

            TestRunner.AssertTrue(Vector2.Distance(at, step.Place) <= step.RadiusMeters, $"The way to '{step.Text}' ends {Vector2.Distance(at, step.Place):F1} m short.");
        }

        TestRunner.AssertTrue(session.CollisionWorld.IsBlocked(Truck, 0.35f, 1.8f), "The truck has to stand in the way.");
        TestRunner.AssertTrue(!session.Soldiers.Any(soldier => soldier.IsPresent && !soldier.IsHostile), "The player is Kestrel, so nobody else is.");
    }

    private static void StepsFollow()
    {
        OutpostSession session = NewRaid();
        ClearOutpost(session);
        TestRunner.AssertTrue(session.Raid is { StepNumber: 0, StepCount: 7, Prompt: "" }, "A raid starts at its first step.");
        Stand(session, new Vector2(-16.2f, 3.4f), new Vector2(-17.6f, 2.2f));
        session.StepSimulation(Use, Step);
        TestRunner.AssertTrue(session.Raid!.StepNumber == 0, "The manifest cannot be taken before its turn.");

        for (int number = 0; number < 7; number++)
        {
            Stand(session, new Vector2(0f, 26f), new Vector2(0f, 40f));
            TestRunner.AssertTrue(session.Raid.Prompt.Length == 0, $"At the gate nothing can be done for '{session.Raid.Current!.Text}'.");
            session.StepSimulation(Use, Step);
            TestRunner.AssertTrue(session.Raid.StepNumber == number && session.Outcome is null, "E far away must do nothing.");
            Finish(session);
            TestRunner.AssertTrue(session.Raid.Banner.SecondsLeft > 0f || number == 5, "A finished step is announced.");
        }

        TestRunner.AssertTrue(session.Raid.IsWon && session.Outcome == true, "Climbing aboard ends the raid well.");
        float played = session.PlayedSeconds;
        Run(session, 0.5f);
        TestRunner.AssertTrue(session.PlayedSeconds == played, "Then the game stands still.");
    }

    private static void PhotographNeedsView()
    {
        OutpostSession session = RaidAt(3);
        Stand(session, new Vector2(6f, -5f), new Vector2(6f, 10f));
        TestRunner.AssertTrue(session.Raid!.Prompt.Length == 0, "Nobody photographs what is behind them.");
        Stand(session, new Vector2(-17f, 4f), Crates);
        TestRunner.AssertTrue(session.Raid.Prompt.Length == 0, "Nobody photographs through a house.");
        Stand(session, new Vector2(6f, -5f), Crates);
        TestRunner.AssertTrue(session.Raid.Prompt == "PRESS E TO TAKE THE PHOTOGRAPH", "Looking at the crates offers the photograph.");
        session.StepSimulation(Use, Step);
        TestRunner.AssertTrue(session.Raid.StepNumber == 4, "The photograph counts.");
    }

    private static void TruckBlowsUp()
    {
        OutpostSession session = RaidAt(4);
        Stand(session, new Vector2(9f, 23.6f), Truck);
        TestRunner.AssertTrue(session.Raid!.Prompt == "PRESS E TO PLANT THE CHARGE", "At the truck the charge can be planted.");
        session.StepSimulation(Use, Step);
        TestRunner.AssertTrue(session.Raid is { Note: "CHARGE SET. GET CLEAR", Prompt: "" }, "The burning charge is announced and no second one offered.");
        Run(session, 3f);
        session.StepSimulation(Use, Step);
        Run(session, 3.8f);
        TestRunner.AssertTrue(session.Raid.StepNumber == 4 && session.Health.Health == PlayerHealthFull, "It goes off after seven seconds, not before.");
        Run(session, 0.4f);
        TestRunner.AssertTrue(session.Raid is { StepNumber: 5, IsTruckWrecked: true, Note: "" }, "The truck has to be a wreck.");
        TestRunner.AssertTrue(session.Health.Health < 60f, $"Whoever stays beside it is badly hurt, not at {session.Health.Health:F0}.");

        OutpostSession away = RaidAt(4);
        Finish(away);
        TestRunner.AssertTrue(away.Health.Health == PlayerHealthFull, "Whoever gets clear is unhurt.");

        // Far guards who know nothing yet come to look.
        OutpostSession heard = RaidAt(4);
        Guard guard = heard.Squad!.Guards[1];
        guard.Hunt(heard.Squad, new Vector2(-22f, -1f), 0f);
        guard.Reset();
        heard.Squad.Hear(new Vector3(9f, 0.5f, 21f), 80f);
        TestRunner.AssertTrue(guard.Alert == GuardAlert.Search, "A blast is heard all over the outpost.");
    }

    private const float PlayerHealthFull = Dustline.Game.Characters.Player.PlayerHealth.Full;

    private static void LastStand()
    {
        OutpostSession session = RaidAt(5);
        int Alive() => session.Squad!.Guards.Count(guard => guard.Body.IsAlive);
        ClearOutpost(session);
        Stand(session, new Vector2(13f, -8f), Helicopter);
        session.Health.Reset();
        TestRunner.AssertTrue(session.Raid!.SecondsLeft == 50, $"The clock starts at 50, not {session.Raid.SecondsLeft}.");
        void Wait(float seconds)
        {
            for (int i = 0; i < seconds / Step; i++)
            {
                session.Health.Reset();
                session.StepSimulation(MovementInputState.Zero, Step);
            }
        }

        Wait(5f);
        TestRunner.AssertTrue(Alive() == 0 && session.Raid.SecondsLeft is 45 or 44, "The first ones take a moment.");
        Wait(1.5f);
        Guard[] first = [.. session.Squad!.Guards.Where(guard => guard.Body.IsAlive)];
        TestRunner.AssertTrue(first.Length == 4 && first.All(guard => guard.Hunts && Vector2.Distance(guard.Body.Position, session.Player.Position) > 12f),
            $"Four attackers have to come from away, not {first.Length}.");
        TestRunner.AssertTrue(first.Select(guard => guard.Body.Position).Distinct().Count() == 4, "Two attackers share a place.");

        // Away from the helicopter the clock stands, and goes on from there.
        int left = session.Raid.SecondsLeft;
        Stand(session, new Vector2(-10f, 20f), Helicopter);
        Wait(3f);
        TestRunner.AssertTrue(session.Raid.SecondsLeft == left, "Away from the helicopter the clock has to wait.");
        Stand(session, new Vector2(13f, -8f), Helicopter);
        Wait(1.2f);
        TestRunner.AssertTrue(session.Raid.SecondsLeft < left, "Back at the helicopter it goes on.");

        Wait(20f);
        TestRunner.AssertTrue(Alive() == 8, $"The second four have to come as well: {Alive()} attack.");
        TestRunner.AssertTrue(session.Squad.Guards.Where(guard => guard.Body.IsAlive).All(guard => guard.Alert == GuardAlert.Fight), "Nobody gives up.");
        Wait(40f);
        TestRunner.AssertTrue(session.Raid.StepNumber == 6 && Alive() == 8, "Nobody else comes, and the helicopter is ready.");

        // Whoever is still on patrol joins in.
        OutpostSession calm = NewRaid();
        Guard[] patrol = calm.Squad!.Guards;
        calm.Raid!.BeginLastStand();
        TestRunner.AssertTrue(patrol.Where(one => one.Body.IsAlive).All(one => one.Hunts && one.Alert == GuardAlert.Fight), "The patrols have to come too.");
    }

    private static void DrumsBurst()
    {
        OutpostSession session = NewRaid();
        SetPieces pieces = Pieces;
        ClearOutpost(session);
        int whole = session.BuildRenderFrame().DynamicModels!.Length;
        var first = new Vector3(8f, 0.6f, 15.3f);
        pieces.OnHit(first);
        Run(session, 0.5f);
        TestRunner.AssertTrue(pieces.BurstDrums == 0, "One bullet only dents a drum.");
        pieces.OnHit(new Vector3(8f, 0.6f, 17f));
        Run(session, 0.1f);
        TestRunner.AssertTrue(pieces.BurstDrums == 0, "A bullet beside it does nothing.");
        Guard guard = session.Squad!.Guards[0];
        guard.Hunt(session.Squad, new Vector2(8f, 16.4f), 0f);
        pieces.OnHit(first);
        session.StepSimulation(MovementInputState.Zero, Step);
        TestRunner.AssertTrue(pieces.BurstDrums == 1, "The second bullet sets it off.");
        TestRunner.AssertTrue(!guard.Body.IsAlive, "Whoever stands beside it falls.");
        Run(session, 1f);
        TestRunner.AssertTrue(pieces.BurstDrums == 3, $"Its two neighbours have to follow, and nothing else: {pieces.BurstDrums}.");
        TestRunner.AssertTrue(session.BuildRenderFrame().DynamicModels!.Length == whole + 3, "Burst drums have to be drawn.");

        session.Restart();
        TestRunner.AssertTrue(pieces.BurstDrums == 0, "A new start brings whole drums.");
        Stand(session, new Vector2(9f, 16.6f), new Vector2(8f, 15f));
        pieces.OnHit(first);
        pieces.OnHit(first);
        session.StepSimulation(MovementInputState.Zero, Step);
        TestRunner.AssertTrue(session.Health.Health < 80f, "A drum beside the player hurts.");
    }

    private static void StartsAgain()
    {
        OutpostSession session = RaidAt(4);
        Stand(session, new Vector2(9f, 23.6f), Truck);
        session.StepSimulation(Use, Step);
        session.Health.Hurt(1000f, Vector3.One);
        session.StepSimulation(Use, Step);
        Run(session, 3f);
        TestRunner.AssertTrue(session.Outcome == false, "A death fails the raid.");
        session.Restart();
        TestRunner.AssertTrue(session.Outcome is null && session.Raid is { StepNumber: 0, IsTruckWrecked: false, Note: "", Prompt: "" }
            && session.Squad!.Guards.Count(guard => guard.Body.IsAlive) == 7, "A new start has to begin with nothing done.");
        Run(session, 8f);
        TestRunner.AssertTrue(!session.Raid!.IsTruckWrecked, "The old charge must not go off.");

        session.StartWaves(Difficulty.Normal);
        TestRunner.AssertTrue(session.Raid is null && session.Waves is not null, "Waves have no goals.");
        session.StartRaid(Difficulty.Normal);
        TestRunner.AssertTrue(session.Waves is null && session.Raid!.StepNumber == 0, "A raid has no waves.");
        session.StartPatrols(Difficulty.Normal);
        TestRunner.AssertTrue(session.Raid is null && session.Soldiers.Any(soldier => soldier.IsPresent && !soldier.IsHostile), "Behind the menus Kestrel is back.");
    }

    private static void CamerasWatch()
    {
        OutpostSession session = NewRaid();
        SecurityCameras cameras = Pieces.Cameras;
        for (int i = 0; i < 60 * 20; i++)
        {
            session.Health.Reset();
            session.StepSimulation(MovementInputState.Zero, Step);
            TestRunner.AssertTrue(cameras.Nearest.Awareness == 0f, "None of them sees the gate.");
        }

        (Vector3 place, float yaw, _) = cameras.All.First();
        var ahead = new Vector2(MathF.Sin(yaw), MathF.Cos(yaw));
        Guard[] near = [.. session.Squad!.Guards.Where(guard => guard.Body.IsAlive && Vector2.Distance(guard.Body.Position, new Vector2(place.X, place.Z)) < 40f)];
        void Before(float meters)
        {
            Stand(session, new Vector2(place.X, place.Z) + (ahead * meters), new Vector2(place.X, place.Z));
        }

        Before(7f);
        bool hasCalled = false;
        for (int i = 0; i < 60 * 5 && !hasCalled; i++)
        {
            session.Health.Reset();
            session.StepSimulation(MovementInputState.Zero, Step);
            hasCalled = cameras.Nearest.Awareness >= 1f;
        }

        TestRunner.AssertTrue(hasCalled && near.All(guard => guard.Alert != GuardAlert.Calm), "Within five seconds it is sure and calls whoever is near.");
        Pieces.OnHit(place);
        TestRunner.AssertTrue(cameras.Working == cameras.Count - 1, "A bullet ends that.");
        session.Restart();
        TestRunner.AssertTrue(cameras.Working == cameras.Count, "A new start has them back.");
        Finish(session);
        Finish(session);
        TestRunner.AssertTrue(cameras.IsOff && cameras.Working == 0 && session.Raid!.StepNumber == 2, "The computer switches all of them off.");
    }

    private static void FilmsRun()
    {
        OutpostSession session = NewRaid();
        session.ShowsScenes = true;
        session.StartRaid(Difficulty.Normal, hasOpening: true);
        Vector2 start = session.Player.Position;
        MovementInputState busy = Use with { MoveAxes = Vector2.UnitY, Fire = true };
        int guns = session.Combat!.Models.Count;
        TestRunner.AssertTrue(session.Scene is { IsOpening: true, ShowsPlace: true }, "The raid begins with a film.");
        float farthest = 0f;
        for (int i = 0; i < 60 * 20 && session.Scene is not null; i++)
        {
            session.StepSimulation(busy, Step);
            RenderFrameState frame = session.BuildRenderFrame();
            farthest = MathF.Max(farthest, Vector3.Distance(frame.Camera.WorldPosition, new Vector3(start.X, 1.6f, start.Y)));
            TestRunner.AssertTrue(session.Scene is null || !frame.DynamicModels!.Any(model => model.IsViewModel), "Nobody sees their own gun from outside.");
        }

        TestRunner.AssertTrue(session.Scene is null && farthest > 12f, "The film shows the place from outside and ends.");
        TestRunner.AssertTrue(session.Player.Position == start && session.Combat.ShotsFired == 0 && session.PlayedSeconds == 0f && session.Raid!.StepNumber == 0,
            "Meanwhile the player does nothing, and the clock waits.");
        TestRunner.AssertTrue(Vector3.Distance(session.BuildRenderFrame().Camera.WorldPosition, session.Combat.CreateCamera(session.Player, session.CollisionWorld, session.HorizontalFocalScale).WorldPosition) < 0.01f,
            "It ends in the player's own eyes.");

        session.StartRaid(Difficulty.Normal, hasOpening: true);
        Run(session, 0.6f);
        session.StepSimulation(MovementInputState.Zero with { AnyPressed = true }, Step);
        session.StepSimulation(MovementInputState.Zero, Step);
        TestRunner.AssertTrue(session.Scene is null, "Any key skips it.");

        while (session.Raid!.StepNumber < 7)
        {
            Finish(session);
        }

        TestRunner.AssertTrue(session.Scene is { IsOpening: false } && session.Outcome is null, "Climbing aboard starts the way home.");
        Vector3 pad = Pieces.HelicopterMiddle;
        Run(session, 5f);
        TestRunner.AssertTrue(Pieces.HelicopterMiddle.Y > pad.Y + 5f, $"After five seconds the helicopter has to be in the air, not {Pieces.HelicopterMiddle.Y - pad.Y:F1} m up.");
        Run(session, 5.2f);
        TestRunner.AssertTrue(session.Outcome == true && Vector3.Distance(Pieces.HelicopterMiddle, pad) > 40f, $"It has to fly away: {Vector3.Distance(Pieces.HelicopterMiddle, pad):F0} m.");
        session.Restart();
        TestRunner.AssertTrue(Pieces.HelicopterMiddle == pad && session.Scene is null, "A new start has the helicopter back.");
    }

    // Walks the shortest way, shoots whoever is in sight, and does what the screen asks for.
    private static void BotFinishes()
    {
        OutpostSession session = NewRaid(difficulty: Difficulty.All[0]);
        NavigationGrid grid = session.Squad!.Grid;
        var route = new List<Vector2>();
        var dice = new Random(4);
        float reaction = 0f;
        float[] times = new float[7];
        for (int i = 0; i < 60 * 60 * 12 && session.Outcome is null; i++)
        {
            RaidPlan.Step step = session.Raid!.Current!;
            Vector2 at = session.Player.Position;
            Vector3 eye = session.Combat!.CreateCamera(session.Player, session.CollisionWorld, session.HorizontalFocalScale).WorldPosition;
            Guard? target = session.Squad.Guards.Where(guard => guard.Body.IsAlive && Vector2.Distance(guard.Body.Position, at) < 40f
                && session.CollisionWorld.IsLineClear(eye, guard.Body.Feet + new Vector3(0f, 1.25f, 0f))).MinBy(guard => Vector2.Distance(guard.Body.Position, at));
            // A human needs a moment before every new target.
            reaction = target is null ? 0.35f : reaction - Step;

            Vector2 goal = session.Raid.Note.Length > 0 ? new Vector2(-1f, 12f) : step.Goal switch
            {
                RaidGoal.Photograph => new Vector2(6f, -5f),
                RaidGoal.Destroy => new Vector2(9f, 23.6f),
                RaidGoal.Hold or RaidGoal.Board => new Vector2(14f, -8.5f),
                RaidGoal.Take => new Vector2(-16.2f, 3.6f),
                _ => step.Place
            };
            grid.FindRoute(at, grid.FindFree(goal), route);
            Vector2 way = route.Count > 0 && Vector2.Distance(at, route[^1]) > 0.5f ? Vector2.Normalize(route[0] - at) : Vector2.Zero;
            Vector3 look = target is not null ? target.Body.Feet + new Vector3(0f, 1.25f, 0f)
                : way == Vector2.Zero || session.Raid.Prompt.Length > 0 ? new Vector3(step.Place.X, 1.1f, step.Place.Y) : new Vector3(at.X + way.X, eye.Y, at.Y + way.Y);
            Vector3 to = look - eye;
            float yaw = MathF.IEEERemainder(MathF.Atan2(to.X, -to.Z) - session.Player.YawRadians, MathF.Tau);
            float pitch = MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length()) - session.Player.PitchRadians;
            const float turn = 0.12f;
            bool isOn = MathF.Abs(yaw) < 0.02f && MathF.Abs(pitch) < 0.03f;
            bool shoots = target is not null && isOn && reaction <= 0f && !session.Combat.Weapon.IsReloading;
            Vector2 walk = target is null ? way : Vector2.Zero;
            session.StepSimulation(new MovementInputState(new Vector2(
                Vector2.Dot(walk, Dustline.Engine.Mathematics.PlanarOrientation.GetRight(session.Player.YawRadians)), Vector2.Dot(walk, session.Player.Forward)), Math.Clamp(yaw, -turn, turn))
            {
                PitchDeltaRadians = Math.Clamp(pitch, -turn, turn),
                Fire = shoots && i % 12 < 6,
                FirePressed = shoots && i % 12 == 0,
                Aim = target is not null,
                ReloadPressed = session.Combat.Weapon.Magazine == 0 || (target is null && session.Combat.Weapon.Magazine < 12),
                UsePressed = session.Raid.Prompt.Length > 0 && target is null && dice.Next(20) == 0
            }, Step);
            times[Math.Min(5, session.Raid.StepNumber)] = session.PlayedSeconds;
        }

        TestRunner.AssertTrue(session.Outcome == true,
            $"The bot got to step {session.Raid!.StepNumber + 1} in {session.PlayedSeconds:F0} s with {session.Combat!.Kills} kills and {session.Health.Health:F0} health at {session.Player.Position}.");
        Console.WriteLine($"       the bot needed {session.PlayedSeconds:F0} s, {session.Combat.Kills} kills; steps ended at {string.Join(", ", times.Select(time => time.ToString("F0", System.Globalization.CultureInfo.InvariantCulture)))} s");
    }

    private static void AllocatesNothing()
    {
        OutpostSession session = RaidAt(5);
        // On Easy nobody throws a grenade at whoever stays put: what flies has to be drawn, and that list costs a little.
        session.Squad!.Difficulty = Difficulty.All[0];
        var ui = new GameUi(session, HudTests.Sheet.Value, new PlayerSettings());
        ui.Play();
        Stand(session, new Vector2(13f, -8f), Helicopter);
        long Frames(int count)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < count; i++)
            {
                session.Health.Reset();
                session.Combat!.Sounds.Pending.Clear();
                session.StepSimulation(MovementInputState.Zero, Step);
                ui.BuildFrame(1920, 1080);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        // Past the first attack, and long enough for the code to be optimised.
        Frames(60 * 10);
        Thread.Sleep(900);
        Frames(60 * 3);
        Thread.Sleep(600);
        Frames(60 * 5);
        long allocated = Frames(60 * 8);
        TestRunner.AssertTrue(allocated == 0, $"Eight seconds of the last stand allocated {allocated} bytes.");
    }

    private static void RadioSpeaks()
    {
        OutpostSession session = RaidAt(3);
        session.Combat!.Sounds.Pending.Clear();
        Finish(session);
        var spoken = new List<string>();
        var shown = new List<string>();
        for (int i = 0; i < 60 * 14; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
            spoken.AddRange(session.Combat.Sounds.Pending.Where(cue => cue.Radio).Select(cue => cue.Name));
            session.Combat.Sounds.Pending.Clear();
            if (session.Raid!.Speaking is RaidPlan.RadioLine line && (shown.Count == 0 || shown[^1] != line.Speaker))
            {
                shown.Add(line.Speaker);
            }
        }

        TestRunner.AssertTrue(spoken.SequenceEqual(["talk1_7_0", "talk1_7_1", "talk1_7_2"]), $"Spoken: {string.Join(", ", spoken)}.");
        TestRunner.AssertTrue(shown.SequenceEqual(["ADRIAN COLE / KESTREL", "TANYA VOLKOV / ECHO", "DAVID MERCER / SPECTER"]), "The names have to go with the voices.");
        TestRunner.AssertTrue(session.Raid!.Speaking is null, "Then the radio is silent.");
    }
}
