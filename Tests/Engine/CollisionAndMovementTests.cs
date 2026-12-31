using System.Numerics;
using Dustline.Engine.Core;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Game.Characters.Player;

namespace Dustline.Tests.Engine;

internal static class CollisionAndMovementTests
{
    public static void Register(TestRunner runner)
    {
        runner.Run("Movement: run, slide, crouch, overhead clearance and reset", Stances);
        runner.Run("Movement: speed builds up and fades within a fifth of a second", SpeedHasWeight);
        runner.Run("Movement: every second step of the run slows down and pushes on", StridePulses);
        runner.Run("Movement: nobody runs on the spot against a wall", WallEndsRun);
        runner.Run("Movement: sideways and backwards is slower, and diagonal input lies between", DiagonalMovementIsNormalized);
        runner.Run("Collision: player stops cleanly before solid wall and slides laterally", WallStopAndSlide);
        runner.Run("Collision: boxes above standing height do not block player", OverheadBoxDoesNotBlock);
        runner.Run("Collision: world half-extent boundary prevents leaving map", WorldBoundaryBlocksMovement);
    }

    private static void Stances()
    {
        var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        var world = new CollisionWorld([]);
        var run = new MovementInputState(Vector2.UnitY, 0f);
        void Steps(MovementInputState input, int count)
        {
            for (int i = 0; i < count; i++) player.Update(input, 1f / 60f, world);
        }

        // Pressing C slides out of a run, but not out of a walk or a sidestep.
        Steps(run with { Walk = true }, 30);
        Steps(run with { Walk = true, Crouch = true, CrouchPressed = true }, 1);
        TestRunner.AssertTrue(!player.IsSliding, "Slid out of a walk.");
        player.Reset();
        Steps(new MovementInputState(Vector2.UnitX, 0f), 30);
        Steps(new MovementInputState(Vector2.UnitX, 0f) { Crouch = true, CrouchPressed = true }, 1);
        TestRunner.AssertTrue(!player.IsSliding, "Slid out of a sidestep.");
        player.Reset();

        Steps(run, 30);
        var low = run with { Crouch = true };
        Steps(low with { CrouchPressed = true }, 1);
        Steps(MovementInputState.Zero, 12);
        TestRunner.AssertNear(player.EyeHeightMeters, 1.05f, 0.001f, "Slide eye");
        if (!player.IsSliding || player.Speed <= 0f) throw new InvalidOperationException("Lost slide momentum.");
        Steps(low, 50);
        TestRunner.AssertTrue(player.Speed is > 1.2f and < 1.61f, $"Held crouch after slide goes {player.Speed} m/s.");
        world = new CollisionWorld([new AxisAlignedBox(new Vector3(-2f, 1.3f, -10f), new Vector3(2f, 2f, 10f))]);
        Steps(MovementInputState.Zero, 20);
        TestRunner.AssertNear(player.EyeHeightMeters, 1.05f, 0.001f, "Stay under cover");
        player.Reset();
        TestRunner.AssertNear(player.EyeHeightMeters, 1.65f, 0.001f, "Reset eye");
    }

    private static void SpeedHasWeight()
    {
        var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        var world = new CollisionWorld([]);
        var run = new MovementInputState(Vector2.UnitY, 0f);
        float SpeedAfter(MovementInputState input, int steps)
        {
            for (int i = 0; i < steps; i++) player.Update(input, 1f / 60f, world);
            return player.Speed;
        }

        // The first step already moves, so that a key never feels dead.
        TestRunner.AssertTrue(SpeedAfter(run, 1) is > 0.3f and < 1f, $"The first step went {player.Speed} m/s.");
        TestRunner.AssertTrue(SpeedAfter(run, 5) is > 2.5f and < 4f, $"After a tenth of a second it goes {player.Speed} m/s.");
        TestRunner.AssertNear(SpeedAfter(run, 7), 6.2f, 0.001f, "Running after a little over a fifth of a second");
        TestRunner.AssertTrue(SpeedAfter(MovementInputState.Zero, 6) is > 2f and < 4f, $"Letting go left {player.Speed} m/s.");
        TestRunner.AssertNear(SpeedAfter(MovementInputState.Zero, 7), 0f, 0.001f, "Standing after a little over a fifth of a second");
        TestRunner.AssertTrue(SpeedAfter(run with { Walk = true }, 60) is > 2.1f and < 2.71f, $"Shift walks at {player.Speed} m/s.");
        player.Reset();
        Vector2 start = player.Position;
        SpeedAfter(MovementInputState.Zero, 1);
        TestRunner.AssertTrue(player.Position == start, "Starting over kept the old speed.");
    }

    private static void StridePulses()
    {
        // Measured in the game this is modelled on: 6.2 m/s, 5 m/s for a moment in every second step, 2.9 steps a second.
        var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        var world = new CollisionWorld([]);
        var run = new MovementInputState(Vector2.UnitY, 0f);
        for (int i = 0; i < 30; i++) player.Update(run, 1f / 60f, world);
        var speeds = new List<float>();
        int footfalls = 0, dips = 0;
        for (int i = 0; i < 600; i++)
        {
            float before = player.Speed, stride = player.Stride;
            player.Update(run, 1f / 60f, world);
            speeds.Add(player.Speed);
            footfalls += (int)(player.Stride / MathF.PI) - (int)(stride / MathF.PI);
            dips += before >= 5.6f && player.Speed < 5.6f ? 1 : 0;
        }

        TestRunner.AssertNear(speeds.Max(), 6.2f, 0.001f, "Fastest");
        TestRunner.AssertTrue(speeds.Min() is > 4.8f and < 5.1f, $"The slow part of the stride goes {speeds.Min()} m/s.");
        TestRunner.AssertTrue(speeds.Average() is > 5.8f and < 6.05f, $"On average it goes {speeds.Average()} m/s.");
        TestRunner.AssertTrue(footfalls is >= 27 and <= 29, $"{footfalls} steps in ten seconds.");
        TestRunner.AssertTrue(Math.Abs((footfalls / 2) - dips) <= 1, $"{dips} pushes in {footfalls} steps.");

        // The first foot comes down at once, whatever the last run ended on.
        for (int i = 0; i < 40; i++) player.Update(MovementInputState.Zero, 1f / 60f, world);
        float from = player.Stride;
        for (int i = 0; i < 9; i++) player.Update(run, 1f / 60f, world);
        TestRunner.AssertTrue((int)(player.Stride / MathF.PI) == (int)(from / MathF.PI) + 1, "The first step is late.");
    }

    private static void WallEndsRun()
    {
        // Forward is towards -Z.
        var world = new CollisionWorld([new AxisAlignedBox(new Vector3(-20f, 0f, -11f), new Vector3(20f, 3f, -10f))]);
        var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        var run = new MovementInputState(Vector2.UnitY, 0f);
        for (int i = 0; i < 180; i++) player.Update(run, 1f / 60f, world);
        float stride = player.Stride;
        for (int i = 0; i < 10; i++) player.Update(run, 1f / 60f, world);
        TestRunner.AssertTrue(player.Speed == 0f && player.Stride == stride, $"Against the wall it goes {player.Speed} m/s and still steps.");
        for (int i = 0; i < 14; i++) player.Update(new MovementInputState(-Vector2.UnitY, 0f), 1f / 60f, world);
        TestRunner.AssertTrue(player.Speed > 0f, "Backing away from a wall takes too long.");
    }

    private static void DiagonalMovementIsNormalized()
    {
        var world = new CollisionWorld([]);
        float Way(float right, float ahead)
        {
            // One long step, which begins outside the slow part of the stride.
            var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
            player.Update(new MovementInputState(new Vector2(right, ahead), 0f), 1.0f, world);
            return player.Position.Length();
        }

        TestRunner.AssertNear(Way(0f, 1f), 6.2f, 1e-3f, "Forwards");
        TestRunner.AssertNear(Way(1f, 0f), 4.9f, 1e-3f, "Sideways");
        TestRunner.AssertNear(Way(0f, -1f), 4.9f, 1e-3f, "Backwards");
        TestRunner.AssertTrue(Way(1f, 1f) is > 4.95f and < 6.15f, $"Diagonally it goes {Way(1f, 1f)} m/s.");
        TestRunner.AssertNear(Way(-1f, -1f), 4.9f, 1e-3f, "Backwards and to the side");
    }

    private static void WallStopAndSlide()
    {
        var wall = new AxisAlignedBox(new Vector3(-2f, 0f, 23f), new Vector3(2f, 3f, 24f));
        var world = new CollisionWorld([wall]);
        var player = new PlayerController(PlayerMovementSettings.Default);
        float dt = (float)FixedTimestepLoop.DefaultStepSeconds;

        for (int step = 0; step < 60; step++)
        {
            player.Update(new MovementInputState(Vector2.UnitY, 0f), dt, world);
        }

        TestRunner.AssertTrue(
            player.Position.Y is >= 24.29f and <= 24.38f,
            $"Player should stop at wall face + radius (~24.3m), got Z={player.Position.Y}.");

        float zBeforeSlide = player.Position.Y;
        player.Update(new MovementInputState(new Vector2(1f, 1f), 0f), dt, world);

        TestRunner.AssertTrue(player.Position.X > 0f, "Player should slide along +X while pressing diagonally into wall.");
        // A shorter step may still fit into what the last full one left, but never nearer than the player is wide.
        TestRunner.AssertTrue(player.Position.Y >= 24.2999f && player.Position.Y <= zBeforeSlide,
            $"Player Z should stay blocked against wall, got {player.Position.Y} after {zBeforeSlide}.");
    }

    private static void OverheadBoxDoesNotBlock()
    {
        var overheadArch = new AxisAlignedBox(new Vector3(-5f, 2.2f, -5f), new Vector3(5f, 4.0f, 5f));
        var world = new CollisionWorld([overheadArch]);

        bool blocked = world.IsBlocked(
            Vector2.Zero,
            PlayerMovementSettings.Default.CollisionRadiusMeters,
            PlayerMovementSettings.Default.StandingHeightMeters);

        TestRunner.AssertTrue(!blocked, "Box starting above player standing height (2.2m > 1.8m) must not block.");
    }

    private static void WorldBoundaryBlocksMovement()
    {
        var world = new CollisionWorld([], worldHalfExtentMeters: 10f);
        Vector2 resolved = world.ResolveHorizontalMovement(new Vector2(9.9f, 0f), new Vector2(1.0f, 0f), 0.3f, 1.8f);
        TestRunner.AssertNear(resolved.X, 9.9f, 1e-5f, "Position X clamped inside boundary");
    }
}
