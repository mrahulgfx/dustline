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
        runner.Run("Movement: sprint, slide, crouch, overhead clearance and reset", Stances);
        runner.Run("Movement: diagonal input is normalized to walk speed", DiagonalMovementIsNormalized);
        runner.Run("Collision: player stops cleanly before solid wall and slides laterally", WallStopAndSlide);
        runner.Run("Collision: boxes above standing height do not block player", OverheadBoxDoesNotBlock);
        runner.Run("Collision: world half-extent boundary prevents leaving map", WorldBoundaryBlocksMovement);
    }

    private static void Stances()
    {
        var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        var world = new CollisionWorld([]);
        var run = new MovementInputState(Vector2.UnitY, 0f) { Sprint = true };
        void Steps(MovementInputState input, int count)
        {
            for (int i = 0; i < count; i++) player.Update(input, 1f / 60f, world);
        }

        Steps(run, 30);
        TestRunner.AssertNear(player.Speed, 5.6f, 0.001f, "Sprint speed");
        var low = run with { Crouch = true };
        Steps(low with { CrouchPressed = true }, 1);
        Steps(MovementInputState.Zero, 12);
        TestRunner.AssertNear(player.EyeHeightMeters, 1.05f, 0.001f, "Slide eye");
        if (!player.IsSliding || player.Speed <= 0f) throw new InvalidOperationException("Lost slide momentum.");
        Steps(low, 50);
        TestRunner.AssertNear(player.Speed, 1.6f, 0.001f, "Held crouch after slide");
        world = new CollisionWorld([new AxisAlignedBox(new Vector3(-2f, 1.3f, -10f), new Vector3(2f, 2f, 10f))]);
        Steps(MovementInputState.Zero, 20);
        TestRunner.AssertNear(player.EyeHeightMeters, 1.05f, 0.001f, "Stay under cover");
        player.Reset();
        TestRunner.AssertNear(player.EyeHeightMeters, 1.65f, 0.001f, "Reset eye");
    }

    private static void DiagonalMovementIsNormalized()
    {
        var world = new CollisionWorld([]);
        var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);

        player.Update(new MovementInputState(new Vector2(1f, 1f), 0f), 1.0f, world);

        float distanceMoved = player.Position.Length();
        TestRunner.AssertNear(
            distanceMoved,
            PlayerMovementSettings.Default.MovementSpeedMetersPerSecond,
            1e-4f,
            "Diagonal distance moved in 1 second");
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
        TestRunner.AssertNear(player.Position.Y, zBeforeSlide, 1e-5f, "Player Z should stay blocked against wall.");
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
