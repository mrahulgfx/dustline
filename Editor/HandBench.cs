using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Models;
using Dustline.Game.Characters.Player;
using Dustline.Game.Combat;
using Dustline.Game.Weapons;

namespace Dustline.Editor;

/// <summary>The player's own arms with a gun, driven by the game's own code, so that they look exactly as they do in play.</summary>
public sealed class HandBench(LoadedModelAsset gun, int firstModel, ShellCasings casings, Func<WeaponDefinition> definition) : Bench
{
    // The gun is drawn with this vertical field of view. The bench gives the world the same, so that lines meet the arms.
    private const float GunViewDegrees = 67f;
    private const int SettleSteps = 45;

    /// <summary>What the arms can do, as the panel calls it.</summary>
    public static readonly string[] Actions = ["holds the gun", "reloads", "aims", "fires", "reloads, empty"];

    private readonly CollisionWorld _floor = new([]);
    private readonly PlayerController _player = new(PlayerMovementSettings.Default, Vector2.Zero);
    private PlayerCombat _combat = null!;

    public int Action { get; set; }

    /// <summary>Where the player walks: right and forwards.</summary>
    public Vector2 Walk { get; set; }

    public override int Length => Action switch
    {
        1 => (int)(definition().ReloadSeconds / StepSeconds) + 20,
        4 => (int)(definition().ReloadSeconds * definition().EmptyReloadFactor / StepSeconds) + 20,
        _ => 90
    };

    public override (float Left, float Right) GripErrors => _combat.View.GripErrors;

    public override (Vector3 Shoulder, Vector3 Elbow, Vector3 Wrist) Arm(bool isLeft) => _combat.View.ArmJoints(isLeft);

    public void Look(float yaw, float pitch) => _player.Turn(yaw, pitch);

    public override RenderFrameState Frames(float aspect)
    {
        float focalScale = 0.5f / (aspect * MathF.Tan(float.DegreesToRadians(GunViewDegrees) / 2f));
        return new RenderFrameState(_combat.CreateCamera(_player, _floor, focalScale), [], [.. _combat.Models])
        {
            Sprites = _combat.Effects.Sprites,
            ViewModelFieldOfViewRadians = _combat.GunFieldOfViewRadians
        };
    }

    protected override void Prepare()
    {
        WeaponDefinition weapon = definition();
        _combat = new PlayerCombat(new PlayerWeapon(weapon), new FirstPersonWeapon(gun, weapon, firstModel), casings, new ShotTargets([]));
        if (Action is 1 or 4)
        {
            // Only a gun that has fired can be loaded again.
            int left = Action == 4 ? 0 : weapon.MagazineCapacity - 1;
            while (_combat.Weapon.Magazine > left)
            {
                _combat.Weapon.Update(MovementInputState.Zero with { Fire = true, FirePressed = true }, StepSeconds);
            }
        }

        for (int i = 0; i < SettleSteps; i++)
        {
            Update(MovementInputState.Zero);
        }
    }

    protected override void Advance() => Update(MovementInputState.Zero with
    {
        ReloadPressed = Action is 1 or 4 && Frame == 0,
        Aim = Action == 2,
        Fire = Action == 3,
        FirePressed = Action == 3 && !definition().Automatic && Frame % 20 == 0
    });

    private void Update(MovementInputState input)
    {
        (float yaw, float pitch) = (_player.YawRadians, _player.PitchRadians);
        input = input with { MoveAxes = Walk };
        _player.Update(input, StepSeconds, _floor, _combat.Weapon.Aim);
        _combat.Update(input, StepSeconds, _player, _floor, 0.57f);
        // The recoil may shake the picture, but it must not carry the view away.
        _player.Turn(yaw - _player.YawRadians, pitch - _player.PitchRadians);
    }
}
