using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Game.Characters.Player;

namespace Dustline.Tests.Engine;

internal static class JumpTests
{
    private const float Step = 1f / 60f;
    private static readonly MovementInputState Leap = MovementInputState.Zero with { JumpPressed = true };
    private static readonly MovementInputState Run = new(Vector2.UnitY, 0f);

    public static void Register(TestRunner runner)
    {
        runner.Run("Jump: over a meter high in about 0.7 seconds, once per press, and the knees give on landing", JumpsAndLands);
        runner.Run("Jump: onto a crate and off again, but not through a roof or over a wall", UsesWhatStandsThere);
    }

    private static (float Highest, float Seconds) Fly(PlayerController player, CollisionWorld world, MovementInputState input)
    {
        player.Update(input with { JumpPressed = true }, Step, world);
        float highest = 0f, seconds = Step;
        while (player.IsInAir && seconds < 3f)
        {
            highest = MathF.Max(highest, player.LiftMeters);
            player.Update(input, Step, world);
            seconds += Step;
        }

        return (highest, seconds);
    }

    private static void JumpsAndLands()
    {
        var world = new CollisionWorld([]);
        var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        float eye = player.EyeHeightMeters;
        (float highest, float seconds) = Fly(player, world, Leap);
        TestRunner.AssertTrue(highest is > 1.1f and < 1.3f && seconds is > 0.6f and < 0.85f, $"{highest:F2} m in {seconds:F2} s.");
        TestRunner.AssertTrue(player.LiftMeters == 0f, "It ends on the ground.");
        float lowest = eye;
        for (int i = 0; i < 60; i++)
        {
            player.Update(MovementInputState.Zero, Step, world);
            lowest = MathF.Min(lowest, player.EyeHeightMeters);
        }

        TestRunner.AssertTrue(lowest < eye - 0.08f && lowest > eye - 0.3f && MathF.Abs(player.EyeHeightMeters - eye) < 0.01f, $"The knees give {eye - lowest:F2} m and straighten.");
        player.Update(Leap with { Crouch = true }, Step, world);
        TestRunner.AssertTrue(!player.IsInAir, "Nobody jumps from a crouch.");
    }

    private static void UsesWhatStandsThere()
    {
        AxisAlignedBox Around(float z, float top, float bottom = 0f, float half = 1f) => new(new Vector3(-2f, bottom, z - half), new Vector3(2f, top, z + half));
        var crate = new CollisionWorld([Around(-4f, 0.9f)]);
        var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        for (int i = 0; i < 20; i++)
        {
            player.Update(Run, Step, crate);
        }

        for (int i = 0; i < 120 && player.Position.Y > -3.9f; i++)
        {
            player.Update(Run with { JumpPressed = i == 0 }, Step, crate);
        }

        for (int i = 0; i < 60; i++)
        {
            player.Update(MovementInputState.Zero, Step, crate);
        }

        TestRunner.AssertTrue(!player.IsInAir && MathF.Abs(player.LiftMeters - 0.9f) < 0.01f, $"The player stands on the crate, not {player.LiftMeters:F2} m up at {player.Position}.");
        for (int i = 0; i < 90; i++)
        {
            player.Update(Run, Step, crate);
        }

        TestRunner.AssertTrue(player.LiftMeters == 0f && player.Position.Y < -6f, "Walking on, they come down behind it.");

        var under = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        (float highest, _) = Fly(under, new CollisionWorld([Around(0f, 3f, bottom: 2.2f, half: 3f)]), Leap);
        TestRunner.AssertTrue(highest < 0.45f, $"A ceiling stops the jump, not at {highest:F2} m.");

        var wall = new CollisionWorld([Around(-3f, 2.5f)]);
        var blocked = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        for (int i = 0; i < 240; i++)
        {
            blocked.Update(Run with { JumpPressed = i % 50 == 0 }, Step, wall);
        }

        TestRunner.AssertTrue(blocked.Position.Y > -2f, "Nobody jumps over a wall.");
    }
}
