using System.Numerics;
using Dustline.Engine.Core;
using Dustline.Engine.Input;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Game.Configuration;
using Dustline.Game.Platform;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

/// <summary>What is drawn between two simulation steps.</summary>
internal static class SmoothMotionTests
{
    private const float Step = 1f / 60f;
    private static readonly MovementInputState Walk = new(Vector2.UnitY, 0f);

    public static void Register(TestRunner runner)
    {
        runner.Run("Smooth motion: every frame moves on by its own time, at 144 Hz and while 60 Hz drifts past the steps", FramesMoveEvenly);
        runner.Run("Smooth motion: the mouse turns the view at once, within its limits, and never that of the dead", MouseIsNotDelayed);
        runner.Run("Smooth motion: the gun and the crosshair stay before the eye while it turns", GunFollowsTheEye);
        runner.Run("Smooth motion: soldiers are drawn halfway between two steps", SoldiersAreBlended);
        runner.Run("Smooth motion: nobody glides to a new place", JumpsAreNotBlended);
        runner.Run("Smooth motion: drawing between steps allocates nothing", BlendingDoesNotAllocate);
        runner.Run("Smooth motion: the mouse movement shown ahead is the one the step takes", PendingLookMatchesTheStep);
    }

    private static void FramesMoveEvenly()
    {
        foreach ((double refresh, double jitter) in new[] { (144.0, 0.0), (60.019, 0.0003) })
        {
            OutpostSession session = GuardTests.NewScene([], 0f);
            for (int i = 0; i < 30; i++)
            {
                session.StepSimulation(Walk, Step);
            }

            var loop = new FixedTimestepLoop();
            var dice = new Random(5);
            // Right before a step, where the screen drifts back and forth over it.
            loop.Advance((1.0 / 60.0) - 0.0001, _ => { });
            float last = session.BuildRenderFrame((float)loop.InterpolationAlpha).Camera.WorldPosition.Z;
            float worst = 0f;
            for (int frame = 0; frame < 120; frame++)
            {
                double elapsed = (1.0 / refresh) + (((dice.NextDouble() * 2.0) - 1.0) * jitter);
                loop.Advance(elapsed, dt => session.StepSimulation(Walk, dt));
                float now = session.BuildRenderFrame((float)loop.InterpolationAlpha).Camera.WorldPosition.Z;
                // The stride itself slows down and pushes on, between these two.
                float speed = (last - now) / (float)elapsed;
                worst = MathF.Max(worst, MathF.Max((4.9f / speed) - 1f, (speed / 6.2f) - 1f));
                last = now;
            }

            TestRunner.AssertTrue(worst < 0.02f, $"At {refresh} Hz a frame was off by {worst:P0} of its way.");
        }
    }

    private static void MouseIsNotDelayed()
    {
        OutpostSession session = GuardTests.NewScene([], 0f);
        session.StepSimulation(MovementInputState.Zero, Step);
        FirstPersonCamera before = session.BuildRenderFrame().Camera;
        session.StepSimulation(MovementInputState.Zero with { TurnDeltaRadians = 0.2f, PitchDeltaRadians = 0.1f }, Step);
        FirstPersonCamera seen = session.BuildRenderFrame(0f, new Vector2(0.05f, 0.02f)).Camera;
        TestRunner.AssertNear(seen.YawRadians, before.YawRadians + 0.25f, 0.002f, "Yaw with the mouse of this very frame");
        TestRunner.AssertNear(seen.PitchRadians, before.PitchRadians + 0.12f, 0.002f, "Pitch with the mouse of this very frame");

        float highest = session.BuildRenderFrame(0.5f, new Vector2(0f, 9f)).Camera.PitchRadians;
        TestRunner.AssertNear(highest, session.Player.Settings.PitchLimitRadians, 0.02f, "The view never tips over");

        session.Health.Hurt(500f, Vector3.One);
        session.StepSimulation(MovementInputState.Zero, Step);
        TestRunner.AssertTrue(session.BuildRenderFrame(0.5f, new Vector2(1f, 0f)).Camera.Equals(session.BuildRenderFrame(0.5f).Camera), "The dead looked around.");
    }

    private static void GunFollowsTheEye()
    {
        OutpostSession session = GuardTests.NewScene([], 0f);
        for (int i = 0; i < 60; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        (Vector3[] Gun, Vector3[] Cross) FromEye(RenderFrameState frame)
        {
            Matrix4x4 view = frame.Camera.CreateViewMatrix();
            return ([.. frame.DynamicModels!.Where(model => model.IsViewModel).SelectMany(model => model.Matrices)
                    .Select(matrix => Vector3.Transform(Vector3.Transform(Vector3.One, matrix), view))],
                [.. frame.Sprites.Where(sprite => sprite.Kind == EffectKind.Crosshair)
                    .SelectMany(sprite => new[] { sprite.Position, sprite.Position + sprite.Up }).Select(point => Vector3.Transform(point, view))]);
        }

        var still = FromEye(session.BuildRenderFrame());
        RenderFrameState turned = session.BuildRenderFrame(1f, new Vector2(0.3f, 0.1f));
        TestRunner.AssertNear(turned.Camera.YawRadians, session.Player.YawRadians + 0.3f, 0.01f, "The view turned");
        var after = FromEye(turned);
        TestRunner.AssertTrue(still.Gun.Length > 3 && still.Cross.Length > 0, "There is no gun or no crosshair to look at.");
        TestRunner.AssertTrue(still.Gun.Zip(after.Gun, Vector3.Distance).Max() < 0.001f, "The gun stayed behind.");
        TestRunner.AssertTrue(still.Cross.Zip(after.Cross, Vector3.Distance).Max() < 0.001f, "The crosshair stayed behind.");
    }

    private static void SoldiersAreBlended()
    {
        OutpostSession session = GuardTests.NewScene([new Vector2(0f, -10f)], 0f);
        for (int i = 0; i < 90; i++)
        {
            session.StepSimulation(Walk, Step);
        }

        Matrix4x4[] Body() => [.. session.BuildRenderFrame().DynamicModels![0].Matrices];
        Matrix4x4[] from = Body();
        session.StepSimulation(Walk, Step);
        Matrix4x4[] to = Body();
        Matrix4x4[] drawn = [.. session.BuildRenderFrame(0.5f).DynamicModels![0].Matrices];
        TestRunner.AssertTrue(from.Zip(to, (a, b) => (a.Translation - b.Translation).Length()).Max() > 1e-4f, "The guard did not stir.");
        for (int i = 0; i < drawn.Length; i++)
        {
            Vector3 middle = (from[i].Translation + to[i].Translation) / 2f;
            TestRunner.AssertTrue(Vector3.Distance(drawn[i].Translation, middle) < 1e-5f, $"Joint {i} is not halfway.");
        }

        TestRunner.AssertTrue(Body().SequenceEqual(to), "Drawing changed the simulation.");
    }

    private static void JumpsAreNotBlended()
    {
        OutpostSession session = GuardTests.NewScene([], 0f);
        session.StepSimulation(Walk, Step);
        TestRunner.AssertTrue(session.Player.TryStandAt(new Vector2(20f, 5f), 1f, 0f, session.CollisionWorld), "There is room.");
        Vector3 eye = session.BuildRenderFrame(0.5f).Camera.WorldPosition;
        TestRunner.AssertTrue(eye.X == 20f && eye.Z == 5f, $"Halfway to a new place the eye is at {eye}.");
    }

    private static void BlendingDoesNotAllocate()
    {
        OutpostSession session = GuardTests.NewScene([new Vector2(0f, -10f)], 0f);
        void Play(int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                session.StepSimulation(Walk with { Fire = i % 60 < 20 }, Step);
                _ = session.BuildRenderFrame(0.3f, new Vector2(0.01f, 0f));
                _ = session.BuildRenderFrame(0.8f);
                session.Health.Reset();
            }
        }

        Play(120);
        long before = GC.GetAllocatedBytesForCurrentThread();
        Play(600);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        TestRunner.AssertTrue(allocated == 0, $"Ten seconds allocated {allocated} bytes.");
    }

    private static void PendingLookMatchesTheStep()
    {
        var input = new WinFormsInputCollector(new InputConfig()) { Sensitivity = 1.3f };
        foreach ((float aim, bool scoped) in new[] { (0f, false), (0.6f, false), (1f, true) })
        {
            input.OnMouseMoved(12, -7);
            Vector2 ahead = input.PendingLook(aim, scoped);
            MovementInputState taken = input.ConsumeStepInput(aim, scoped);
            TestRunner.AssertTrue(ahead.X > 0f && ahead.Y > 0f, "Right and up are not positive.");
            TestRunner.AssertTrue(ahead == new Vector2(taken.TurnDeltaRadians, taken.PitchDeltaRadians), "The step turns by something else.");
            TestRunner.AssertTrue(input.PendingLook(aim, scoped) == Vector2.Zero, "The movement counts twice.");
        }
    }
}
