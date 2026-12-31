using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Rendering;
using Dustline.Game.Combat;
using Dustline.Game.Configuration;
using Dustline.Game.UI;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

/// <summary>The briefing at the headquarters, the way to the outpost, and what is said over the radio.</summary>
internal static class BriefingTests
{
    private const float Step = 1f / 60f;

    public static void Register(TestRunner runner)
    {
        runner.Run("Briefing: seven approved lines, every camera in the room and clear of the one before", PlanIsSound);
        runner.Run("Briefing: people stand on the floor, whoever speaks moves their lips, and the voices come in order", PeopleTalk);
        runner.Run("Arrival: the truck rolls to the barrier, Kestrel jumps down and is gone once the player sees with their own eyes", TruckArrives);
        runner.Run("Briefing: a key goes on to the outpost, the next one to the game", KeysSkip);
        runner.Run("Radio: approved words at the start, after the manifest and after the truck", RadioGuides);
    }

    private static (OutpostSession Session, RaidCast Cast) NewFilm()
    {
        OutpostCharacters characters = OutpostCharacters.Load(OutpostAssets.Root);
        PlayerCombat combat = PlayerCombat.Load(OutpostAssets.Root, "m4a1", characters.Models, new ShotTargets(characters.Soldiers));
        var level = OutpostAssets.LoadLevel();
        SetPieces pieces = SetPieces.Load(OutpostAssets.Root, level, characters.Models);
        RaidCast cast = RaidCast.Load(OutpostAssets.Root, level, characters, pieces);
        var session = new OutpostSession(level, soldiers: characters.Soldiers, combat: combat, pieces: pieces, cast: cast) { EndsWithDeath = true, ShowsScenes = true };
        session.StartRaid(Difficulty.Normal, hasOpening: true);
        return (session, cast);
    }

    private static void PlanIsSound()
    {
        RaidPlan plan = RaidPlan.Load(OutpostAssets.Root);
        string[] words = [.. plan.Headquarters!.Shots.Select(shot => shot.Line!.Words)];
        TestRunner.AssertTrue(words.SequenceEqual([
            "One of our aircraft went missing over Karsovia. Nobody will say what it was carrying.",
            "Satellites have found our equipment at an old border checkpoint. The Saltmen hold it now.",
            "Find the cargo manifest. Photograph the crates. Then burn their fuel and get out.",
            "In and out. Nobody will even know you were there.",
            "You just asked me to blow up a truck.",
            "Quietly.",
            "The helicopter leaves in ten minutes. Good luck, Kestrel."]), "Only the approved words are spoken.");
        Vector3 before = new(1000f);
        foreach (RaidPlan.Shot shot in plan.Headquarters.Shots)
        {
            var from = new Vector3(shot.From[0], shot.From[1], shot.From[2]);
            Vector3 end = from + (new Vector3(shot.Slide[0], shot.Slide[1], shot.Slide[2]) * shot.Seconds);
            foreach (Vector3 at in (Vector3[])[from, end])
            {
                TestRunner.AssertTrue(MathF.Abs(at.X) < 6.2f && MathF.Abs(at.Z) < 4.7f && at.Y is > 0.4f and < 3f, $"The camera at {at} has to be inside the room.");
            }

            // Nearer than this, the picture would swing over instead of cutting.
            TestRunner.AssertTrue(Vector3.Distance(before, from) > 1f, $"The camera at {from} is too close to where the last one ended.");
            TestRunner.AssertTrue(shot.Seconds > shot.Line!.Seconds, "Nobody is cut off.");
            before = end;
        }
    }

    private static void PeopleTalk()
    {
        (OutpostSession session, RaidCast cast) = NewFilm();
        RaidPlan plan = session.RaidPlan;
        TestRunner.AssertTrue(session.Scene is { IsInBriefing: true }, "The raid begins at the headquarters.");
        var spoken = new List<string>();
        float[] widest = new float[cast.People.Count];
        RaidPlan.RadioLine? last = null;
        for (int i = 0; i < 60 * 60 && session.Scene is { IsInBriefing: true }; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
            RaidPlan.RadioLine? line = session.Scene!.Line;
            if (line is not null && line != last)
            {
                spoken.Add(line.Voice);
            }

            last = line;
            if (session.Scene.IsInBriefing && line is not null)
            {
                int speaker = plan.Headquarters!.Shots[session.Scene.ShotNumber].Speaker;
                widest[speaker] = MathF.Max(widest[speaker], cast.People[speaker].Rig.MouthOpen);
                for (int other = 0; other < widest.Length; other++)
                {
                    TestRunner.AssertTrue(other == speaker || cast.People[other].Rig.MouthOpen < 0.35f, "Whoever listens keeps their mouth shut.");
                }
            }

            foreach (var person in cast.People)
            {
                (Vector3 left, Vector3 right) = person.Rig.Ankles;
                float sole = MathF.Min(left.Y, right.Y);
                TestRunner.AssertTrue(MathF.Abs(person.Feet.Y - RaidCast.Room.Y) < 1e-3f && sole is > 0.05f and < 0.2f, $"Their feet have to stand on the floor, not {sole:F2} m over it.");
            }
        }

        TestRunner.AssertTrue(spoken.SequenceEqual(plan.Headquarters!.Shots.Select(shot => shot.Line!.Voice)), "All seven lines come in order.");
        TestRunner.AssertTrue(widest.All(open => open > 0.5f), $"Everybody's lips move: {string.Join(", ", widest.Select(open => open.ToString("F2")))}.");
        TestRunner.AssertTrue(session.Combat!.Sounds.Pending.Count(cue => cue.Radio) == 7, "Seven voices are played.");
    }

    private static void TruckArrives()
    {
        (OutpostSession session, RaidCast cast) = NewFilm();
        while (session.Scene is { IsArriving: false })
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        // He gets his place in the first step.
        session.StepSimulation(MovementInputState.Zero, Step);
        Vector3 start = cast.TruckPlace;
        float highest = 0f, fastestFall = 0f;
        Vector3 before = cast.Jumper.Feet;
        while (session.Scene is { IsArriving: true })
        {
            session.StepSimulation(MovementInputState.Zero, Step);
            if (!session.Scene.IsArriving)
            {
                // The next picture has him at the gate.
                break;
            }

            Vector3 feet = cast.Jumper.Feet;
            float over = feet.Y - session.CollisionWorld.GroundHeight(new Vector2(feet.X, feet.Z));
            highest = MathF.Max(highest, over);
            fastestFall = MathF.Max(fastestFall, (before.Y - feet.Y) / Step);
            TestRunner.AssertTrue(over > -0.05f, "He never sinks into the ground.");
            before = feet;
        }

        TestRunner.AssertTrue(Vector3.Distance(start, cast.TruckPlace) > 12f && cast.TruckPlace.Z > 45.5f, "The truck comes a good way and stops before the barrier.");
        TestRunner.AssertTrue(highest > 1.1f && fastestFall is > 3f and < 8f, $"He jumps down from the bed: {highest:F2} m, {fastestFall:F1} m/s.");
        while (session.Scene is not null)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        RenderFrameState frame = session.BuildRenderFrame();
        TestRunner.AssertTrue(!frame.DynamicModels!.Any(cast.Models.Contains), "In play nobody of the film is left.");
    }

    private static void KeysSkip()
    {
        (OutpostSession session, _) = NewFilm();
        MovementInputState key = MovementInputState.Zero with { AnyPressed = true };
        void Wait()
        {
            for (int i = 0; i < 40; i++)
            {
                session.StepSimulation(MovementInputState.Zero, Step);
            }
        }

        Wait();
        int before = session.Combat!.Sounds.Generation;
        session.StepSimulation(key, Step);
        TestRunner.AssertTrue(session.Scene is { IsInBriefing: false, ShowsPlace: true } && session.Combat.Sounds.Generation > before, "The first key goes to the outpost, and the voice stops.");
        Wait();
        session.StepSimulation(key, Step);
        session.StepSimulation(MovementInputState.Zero, Step);
        TestRunner.AssertTrue(session.Scene is null, "The second one starts the game.");
    }

    private static void RadioGuides()
    {
        OutpostSession session = RaidTests.NewRaid();
        string Next()
        {
            for (int i = 0; i < 600; i++)
            {
                session.Health.Reset();
                session.StepSimulation(MovementInputState.Zero, Step);
                if (session.Raid!.Speaking is RaidPlan.RadioLine line)
                {
                    return line.Words;
                }
            }

            return "";
        }

        string start = Next();
        session.Raid!.Skip();
        session.Raid.Skip();
        session.Raid.Skip();
        string manifest = Next();
        session.Raid.Skip();
        session.Raid.Skip();
        string truck = Next();
        TestRunner.AssertTrue(start == "You're at the south gate. Seven guards. Take your time.", $"At the gate: '{start}'.");
        TestRunner.AssertTrue(manifest == "That's the manifest. The crates are next to the helicopter.", $"After the manifest: '{manifest}'.");
        TestRunner.AssertTrue(truck == "That woke them up. Get to the helicopter and hold on.", $"After the truck: '{truck}'.");
        TestRunner.AssertTrue(session.RaidPlan.ClosingLine?.Words == "Very quiet. I'm impressed.", "On the way home David has the last word.");
    }
}
