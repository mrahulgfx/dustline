using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Game.Characters.Player;
using Dustline.Game.Combat;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

/// <summary>What a shot does to the picture, and a hit to the player.</summary>
internal static class ShotTests
{
    private const float Step = 1f / 60f;
    private static readonly MovementInputState Click = MovementInputState.Zero with { Fire = true, FirePressed = true };

    public static void Register(TestRunner runner)
    {
        runner.Run("Shot: the flash is wide from a pistol, less so from a gun that keeps firing or is aimed", FlashIsSeen);
        runner.Run("Shot: a guard's flash is as before", GuardFlashStays);
        runner.Run("Hit: the player is shoved away from the shot and the view jolts, but the aim stays", HitShoves);
        runner.Run("Hit: walls hold, many hits do not add up, and the dead are left alone", ShovesAreBounded);
    }

    /// <summary>Mean width of the flash over many shots, as a part of the picture's width. The flame fills a little less than half of it.</summary>
    private static float FlashOf(string weapon, bool aim)
    {
        CollisionWorld world = new([]);
        PlayerCombat combat = PlayerCombat.Load(OutpostAssets.Root, weapon, [], new ShotTargets([]));
        var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        const float focalScale = FirstPersonCamera.DefaultHorizontalFocalScale;
        MovementInputState hold = MovementInputState.Zero with { Aim = aim };
        for (int i = 0; i < 60; i++)
        {
            combat.Update(hold, Step, player, world, focalScale);
        }

        float sum = 0f;
        const int shots = 12;
        for (int shot = 0; shot < shots; shot++)
        {
            combat.Update(hold with { Fire = true, FirePressed = true }, Step, player, world, focalScale);
            FirstPersonCamera camera = combat.CreateCamera(player, world, focalScale);
            EffectSprite flash = combat.Effects.Sprites.First(sprite => sprite.Kind == EffectKind.Flash);
            sum += 2f * flash.Right.Length() / Vector3.Dot(flash.Position - camera.WorldPosition, camera.Forward3D) * camera.HorizontalFocalScale;
            for (int i = 0; i < 25; i++)
            {
                combat.Update(hold, Step, player, world, focalScale);
            }

            combat.Weapon.AddReserve(1);
            if (combat.Weapon.Magazine < 2)
            {
                break;
            }
        }

        return sum / shots;
    }

    private static void FlashIsSeen()
    {
        float pistol = FlashOf("p226", aim: false);
        float rifle = FlashOf("m4a1", aim: false);
        float aimed = FlashOf("p226", aim: true);
        TestRunner.AssertTrue(pistol is > 0.42f and < 0.56f, $"The pistol's flash fills {pistol:P0} of the width.");
        // Ten a second of that size would hide what is being shot at, and hurt the eyes.
        TestRunner.AssertTrue(rifle is > 0.3f and < 0.42f, $"The rifle's flash fills {rifle:P0} of the width.");
        TestRunner.AssertTrue(aimed is > 0.2f and < 0.36f, $"Behind a pistol's sights it fills {aimed:P0} of the width.");
    }

    private static void GuardFlashStays()
    {
        var effects = new CombatEffects();
        effects.MuzzleFlash(new Vector3(0f, 1.6f, -10f), Vector3.UnitZ);
        effects.Build(new FirstPersonCamera(Vector2.Zero, 1.6f, 0f), 0f, 0f);
        float half = effects.Sprites.First(sprite => sprite.Kind == EffectKind.Flash).Right.Length();
        TestRunner.AssertTrue(half is >= 0.07f and <= 0.121f, $"A guard's flash is {half} m.");
    }

    private static OutpostSession Scene(params AxisAlignedBox[] boxes)
    {
        OutpostSession session = GuardTests.NewScene([], 0f, boxes);
        for (int i = 0; i < 40; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        return session;
    }

    private static void HitFrom(OutpostSession session, Vector3 muzzle) => session.Squad!.Fire(muzzle, session.Squad.PlayerEye, hits: true);

    private static void HitShoves()
    {
        // From the front, the back and the right.
        foreach (Vector3 muzzle in new Vector3[] { new(0f, 1.6f, -10f), new(0f, 1.6f, 10f), new(10f, 1.6f, 0f) })
        {
            OutpostSession session = Scene();
            Vector2 from = session.Player.Position;
            float yaw = session.Player.YawRadians, pitch = session.Player.PitchRadians;
            FirstPersonCamera calm = session.BuildRenderFrame().Camera;
            HitFrom(session, muzzle);
            float jolt = 0f, last = 0f, snap = 0f;
            for (int i = 0; i < 60; i++)
            {
                session.StepSimulation(MovementInputState.Zero, Step);
                FirstPersonCamera now = session.BuildRenderFrame().Camera;
                float off = new Vector2(now.PitchRadians - calm.PitchRadians, now.RollRadians).Length();
                snap = MathF.Max(snap, MathF.Abs(off - last));
                jolt = MathF.Max(jolt, off);
                last = off;
            }

            Vector2 moved = session.Player.Position - from;
            Vector2 away = -Vector2.Normalize(new Vector2(muzzle.X, muzzle.Z));
            TestRunner.AssertTrue(Vector2.Dot(moved, away) is > 0.1f and < 0.22f, $"A hit from {muzzle} moved the player by {moved}.");
            TestRunner.AssertTrue(jolt is > 0.02f and < 0.06f && snap < 0.03f, $"The view jolts by {jolt}, {snap} in one step.");
            TestRunner.AssertTrue(last < 0.002f, $"The view is still off by {last}.");
            TestRunner.AssertTrue(session.Player.YawRadians == yaw && session.Player.PitchRadians == pitch, "A hit must not turn the player's aim away.");
        }
    }

    private static void ShovesAreBounded()
    {
        // A wall right behind the player.
        OutpostSession walled = Scene(new AxisAlignedBox(new Vector3(-5f, 0f, 0.35f), new Vector3(5f, 3f, 1f)));
        HitFrom(walled, new Vector3(0f, 1.6f, -10f));
        for (int i = 0; i < 30; i++)
        {
            walled.StepSimulation(MovementInputState.Zero, Step);
        }

        TestRunner.AssertTrue(walled.Player.Position.Y < 0.051f, "The player was pushed into the wall.");

        OutpostSession session = Scene();
        float fastest = 0f;
        for (int i = 0; i < 10; i++)
        {
            session.Health.Reset();
            HitFrom(session, new Vector3(0f, 1.6f, -10f));
            HitFrom(session, new Vector3(0f, 1.6f, -10f));
            session.StepSimulation(MovementInputState.Zero, Step);
            fastest = MathF.Max(fastest, session.Player.Speed);
        }

        TestRunner.AssertTrue(fastest is > 1f and < 3.6f, $"Twenty hits threw the player at {fastest} m/s.");
        session.Health.Hurt(500f, new Vector3(0f, 1.6f, -10f));
        for (int i = 0; i < 20; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        Vector2 lies = session.Player.Position;
        HitFrom(session, new Vector3(0f, 1.6f, -10f));
        session.StepSimulation(MovementInputState.Zero, Step);
        TestRunner.AssertTrue(session.Player.Position == lies, "The dead were shoved.");
    }
}
