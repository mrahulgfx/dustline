using System.Numerics;
using Dustline.Engine.Core;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Game.Characters.Player;

namespace Dustline.Tests.Engine;

internal static class FixedTimestepLoopTests
{
    public static void Register(TestRunner runner)
    {
        runner.Run("FixedTimestep: frame-rate-independent simulation reaches identical state", FrameRateIndependence);
        runner.Run("FixedTimestep: large frame hitch is clamped to MaxFrameDeltaSeconds", LargeFrameSpikeIsClamped);
        runner.Run("FixedTimestep: Reset clears accumulated remainder", ResetClearsRemainder);
    }

    private static void FrameRateIndependence()
    {
        var emptyWorld = new CollisionWorld([]);
        var steadyPlayer = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        var jitteryPlayer = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);

        var steadyLoop = new FixedTimestepLoop();
        var jitteryLoop = new FixedTimestepLoop();
        var forwardInput = new MovementInputState(Vector2.UnitY, 0.01f);

        int steadySteps = 0;
        for (int frame = 0; frame < 60; frame++)
        {
            steadySteps += steadyLoop.Advance(1.0 / 60.0, dt => steadyPlayer.Update(forwardInput, dt, emptyWorld));
        }

        // Feed irregular frame durations summing to 1.0 second (none exceeding the 0.1s clamp).
        double[] irregularDeltas = [0.005, 0.045, 0.02, 0.08, 0.05, 0.01, 0.09, 0.03, 0.07, 0.06, 0.04, 0.05, 0.05, 0.08, 0.02, 0.09, 0.01, 0.05, 0.05, 0.1];
        int jitterySteps = 0;
        foreach (double delta in irregularDeltas)
        {
            jitterySteps += jitteryLoop.Advance(delta, dt => jitteryPlayer.Update(forwardInput, dt, emptyWorld));
        }

        // Floating-point sum of 1/60 * 60 can stop at 59 or 60 depending on rounding; top off with 1 microsecond if needed.
        steadySteps += steadyLoop.Advance(1e-6, dt => steadyPlayer.Update(forwardInput, dt, emptyWorld));
        jitterySteps += jitteryLoop.Advance(1e-6, dt => jitteryPlayer.Update(forwardInput, dt, emptyWorld));

        TestRunner.AssertTrue(steadySteps == 60, $"Expected 60 steady steps, got {steadySteps}.");
        TestRunner.AssertTrue(jitterySteps == 60, $"Expected 60 jittery steps, got {jitterySteps}.");
        TestRunner.AssertNear(jitteryPlayer.Position.X, steadyPlayer.Position.X, 1e-4f, "Position.X");
        TestRunner.AssertNear(jitteryPlayer.Position.Y, steadyPlayer.Position.Y, 1e-4f, "Position.Z");
        TestRunner.AssertNear(jitteryPlayer.YawRadians, steadyPlayer.YawRadians, 1e-4f, "YawRadians");
    }

    private static void LargeFrameSpikeIsClamped()
    {
        var loop = new FixedTimestepLoop(stepSeconds: 1.0 / 60.0, maxFrameDeltaSeconds: 0.1);
        int steps = loop.Advance(5.0, _ => { });
        TestRunner.AssertTrue(steps == 6, $"Expected 6 clamped steps for 0.1s cap at 60 Hz, got {steps}.");
    }

    private static void ResetClearsRemainder()
    {
        var loop = new FixedTimestepLoop(stepSeconds: 0.1, maxFrameDeltaSeconds: 0.5);
        int first = loop.Advance(0.08, _ => { });
        TestRunner.AssertTrue(first == 0, "Sub-step should not trigger a tick.");
        TestRunner.AssertTrue(loop.InterpolationAlpha > 0.7, "Accumulator should hold sub-step alpha.");

        loop.Reset();
        TestRunner.AssertTrue(loop.InterpolationAlpha == 0.0, "Reset should clear interpolation alpha.");
    }
}
