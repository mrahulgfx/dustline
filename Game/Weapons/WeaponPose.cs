using System.Numerics;
using Dustline.Engine.Animation;
using static Dustline.Game.Weapons.WeaponMath;

namespace Dustline.Game.Weapons;

/// <summary>
/// Where the gun is in the player's view: at the hip or the eye, swaying with the steps, hanging behind the turn,
/// rolled over in a reload, jumping with a shot, and up beside the head at a wall.
/// </summary>
/// <remarks>Ported from <c>animate_gun</c> in <c>GameInRust/native/src/game.rs</c>. Lengths are in the guns' own units.</remarks>
internal sealed class WeaponPose
{
    // Where the model hangs from the point it is turned about.
    private static readonly Vector3 GunOffset = new(0f, -0.11f, -0.59f);
    private static readonly Vector3 GripPoint = new(0f, -0.17f, -0.39f);
    private const float Quickness = 38f;

    private Follower _place;
    private Follower _turn;
    private bool _isFresh = true;

    /// <summary>The gun's own space seen from the eye, in units.</summary>
    public BoneTransform Update(PlayerWeapon weapon, in ReloadMotion reload, float deltaSeconds)
    {
        float aim = weapon.Aim;
        float hip = 1f - aim;
        float motion = weapon.Motion;
        float stride = MathF.Sin(weapon.Bob);
        float sway = MathF.Sin(weapon.Bob * 0.5f);
        float step = motion * stride * hip;
        float breath = MathF.Sin(weapon.Seconds * 1.7f) * (1f - motion) * (1f - (0.7f * aim));
        float lift = reload.Lift;
        float seat = reload.Seat;
        float slap = reload.Slap;
        float sight = weapon.Definition.SightHeight - 0.11f;
        Vector2 lag = weapon.Lag;

        // In a reload the muzzle goes up to the left and the magazine well turns towards the player.
        var rolled = new Vector3(0.6f, 0.52f, -0.62f);
        Vector3 raise = Hang(rolled, new Vector3(0.24f, -0.4f, -0.6f)) - new Vector3(0.21f, -sight - 0.135f, 0f);
        Vector3 over = rolled - new Vector3(0f, 0.115f, -0.045f) - new Vector3(0f, 0f, 0.3f * reload.Fling / MathF.Max(0.1f, lift));

        var place = new Vector3(
            ((0.21f + (sway * 0.014f * motion)) * hip) + (raise.X * lift) + (lag.X * 0.12f),
            -sight - (0.135f * hip) + (0.014f * step) + (raise.Y * lift) + (0.0025f * breath) + (0.014f * seat),
            (raise.Z * lift) + (0.03f * slap));
        var turn = new Vector3(
            (over.X * lift) + (0.018f * step) + lag.Y + (0.03f * seat) + (0.04f * slap),
            (0.115f * hip) + (over.Y * lift) + (0.023f * motion * sway * hip) + lag.X,
            (-0.045f * hip) + (over.Z * lift) + (0.04f * motion * sway * hip) - (0.07f * weapon.Strafe * hip) + (0.005f * breath * hip));

        // Move both hands with the rifle and leave the sights and reload paths clear.
        float carry = weapon.Carry * hip * (1f - lift);
        place.Y -= 0.028f * carry;
        turn += new Vector3(-0.115f, 0.12f, -0.10f) * carry;

        // Close to a wall it points up beside the head, where it needs no room ahead.
        float near = weapon.WallRaise * (2f - weapon.WallRaise);
        Vector3 grip = Vector3.Lerp(place - Hang(turn, Vector3.Zero), new Vector3(0.23f, -0.55f, -0.31f), near);
        turn = Vector3.Lerp(turn, new Vector3(1.42f, 0.05f, -0.3f), near);
        place = Hang(turn, grip);

        // The gun has weight: it follows its place smoothly. Only the kick acts at once.
        if (_isFresh)
        {
            _place.Snap(place);
            _turn.Snap(turn);
            _isFresh = false;
        }

        place = _place.MoveTo(place, Quickness, deltaSeconds);
        turn = _turn.MoveTo(turn, Quickness, deltaSeconds);
        Vector3 punch = weapon.Punch;
        Quaternion rotation = Euler(turn + new Vector3(punch.Y, 0.3f * punch.Z, punch.Z));
        return new BoneTransform(place + new Vector3(0f, 0f, punch.X) + Vector3.Transform(GunOffset, rotation), rotation, 1f);
    }

    /// <summary>Where the gun hangs so that its grip is at <paramref name="grip"/> with this turn.</summary>
    private static Vector3 Hang(Vector3 turn, Vector3 grip) => grip - Vector3.Transform(GripPoint, Euler(turn));
}
