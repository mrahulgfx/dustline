using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Rendering;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

/// <summary>What the player sees of their own run: the head, the hands, and what stays calm.</summary>
internal static class RunTests
{
    private const float Step = 1f / 60f;
    private static readonly MovementInputState Run = new(Vector2.UnitY, 0f);

    public static void Register(TestRunner runner)
    {
        runner.Run("Run: the head dips five centimeters after every footfall, and the view stays level", HeadDips);
        runner.Run("Run: the gun swings wide and slowly from side to side, lowest in the middle", GunSwings);
        runner.Run("Run: a walk and the sights are calmer, standing is still", WalkIsCalmer);
    }

    /// <summary>One sample for each step after a second of moving: seconds, eye height, gun from the eye and stride.</summary>
    private static List<(float Seconds, float Eye, Vector2 Gun, float Muzzle, float Stride, float Pitch)> Record(MovementInputState input, float seconds)
    {
        OutpostSession session = GuardTests.NewScene([], 0f);
        for (int i = 0; i < 60; i++)
        {
            session.StepSimulation(input, Step);
        }

        var samples = new List<(float, float, Vector2, float, float, float)>();
        for (int i = 0; i < seconds / Step; i++)
        {
            session.StepSimulation(input, Step);
            RenderFrameState frame = session.BuildRenderFrame();
            // Gun and muzzle, in pixels of a picture 1080 high.
            Matrix4x4 gun = frame.DynamicModels!.Where(model => model.IsViewModel).ElementAt(1).Matrices[0] * frame.Camera.CreateViewMatrix();
            Vector3 at = Vector3.Transform(Vector3.Zero, gun);
            float focal = 540f / MathF.Tan(frame.ViewModelFieldOfViewRadians / 2f);
            Vector3 muzzle = session.Combat!.View.MuzzleFromEye;
            samples.Add((i * Step, frame.Camera.EyeHeightMeters, new Vector2(at.X, at.Y) / -at.Z * focal, muzzle.X / -muzzle.Z * focal, session.Player.Stride, frame.Camera.PitchRadians));
        }

        return samples;
    }

    private static void HeadDips()
    {
        var run = Record(Run, 7f);
        float highest = run.Max(sample => sample.Eye), lowest = run.Min(sample => sample.Eye);
        TestRunner.AssertTrue(highest - lowest is > 0.045f and < 0.055f, $"The head moves {highest - lowest} m.");
        TestRunner.AssertTrue(highest < 1.65f, "A runner is never taller than somebody who stands.");
        TestRunner.AssertTrue(run.Max(sample => sample.Pitch) - run.Min(sample => sample.Pitch) < 0.001f, "The view nods.");

        // From each footfall to the lowest point after it.
        var delays = new List<float>();
        for (int i = 1; i < run.Count - 25; i++)
        {
            if ((int)(run[i].Stride / MathF.PI) != (int)(run[i - 1].Stride / MathF.PI))
            {
                delays.Add(run.Skip(i).Take(21).MinBy(sample => sample.Eye).Seconds - run[i].Seconds);
            }
        }

        TestRunner.AssertTrue(delays.Count > 15 && delays.All(delay => delay is > 0.06f and < 0.17f),
            $"The knees give {delays.Min()} to {delays.Max()} s after the foot is down.");
    }

    private static void GunSwings()
    {
        var run = Record(Run, 8f);
        float wide = run.Max(sample => sample.Gun.X) - run.Min(sample => sample.Gun.X);
        float high = run.Max(sample => sample.Gun.Y) - run.Min(sample => sample.Gun.Y);
        TestRunner.AssertTrue(wide is > 75f and < 105f, $"The gun swings {wide} pixels wide.");
        TestRunner.AssertTrue(high is > 24f and < 40f, $"The gun swings {high} pixels high.");

        // The whole gun swings, the muzzle less because it is farther away. It must not turn about its tip.
        float muzzle = run.Max(sample => sample.Muzzle) - run.Min(sample => sample.Muzzle);
        TestRunner.AssertTrue(muzzle is > 30f and < 75f, $"The muzzle swings {muzzle} pixels wide.");
        TestRunner.AssertTrue(run.MaxBy(sample => sample.Gun.X).Muzzle > run.MinBy(sample => sample.Gun.X).Muzzle + 25f, "The muzzle swings the other way.");

        float middle = (run.Max(sample => sample.Gun.X) + run.Min(sample => sample.Gun.X)) / 2f;
        int swings = Enumerable.Range(1, run.Count - 1).Count(i => run[i - 1].Gun.X < middle && run[i].Gun.X >= middle);
        TestRunner.AssertTrue(swings is 8 or 9, $"{swings} swings in eight seconds.");
        float inside = run.Where(sample => MathF.Abs(sample.Gun.X - middle) < wide * 0.1f).Average(sample => sample.Gun.Y);
        float outside = run.Where(sample => MathF.Abs(sample.Gun.X - middle) > wide * 0.4f).Average(sample => sample.Gun.Y);
        TestRunner.AssertTrue(outside - inside > 10f, $"The gun does not hang lowest in the middle: {inside} and {outside}.");
    }

    private static void WalkIsCalmer()
    {
        float Head(MovementInputState input)
        {
            var samples = Record(input, 4f);
            return samples.Max(sample => sample.Eye) - samples.Min(sample => sample.Eye);
        }

        TestRunner.AssertTrue(Head(Run with { Walk = true }) is > 0.01f and < 0.028f, "A walk shakes the head too much or not at all.");
        TestRunner.AssertTrue(Head(Run with { Aim = true }) < 0.028f, "Behind the sights the head has to be calm.");
        TestRunner.AssertTrue(Head(MovementInputState.Zero) < 0.0005f, "Somebody who stands is still.");
    }
}
