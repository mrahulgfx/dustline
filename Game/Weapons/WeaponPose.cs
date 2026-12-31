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
    private static readonly Vector3 RifleOffset = new(0f, -0.11f, -0.59f);
    private static readonly Vector3 PistolOffset = new(0f, -0.1f, -0.91f);
    private static readonly Vector3 RifleGrip = new(0f, -0.17f, -0.39f);
    private static readonly Vector3 PistolGrip = new(0.02f, -0.15f, -0.77f);
    private const float Quickness = 38f;
    // The hands swing slower than the feet step: once to both sides in 0.96 seconds of a run.
    private const float SwingsPerStride = 0.73f;
    private const float SwingWidth = 0.031f;
    private const float SwingDepth = 0.0115f;

    private Follower _place;
    private Follower _turn;
    private bool _isFresh = true;

    /// <summary>Takes its next place at once, as after it was out of sight.</summary>
    public void Snap() => _isFresh = true;

    /// <summary>The gun's own space seen from the eye, in units.</summary>
    /// <param name="weapon">The workings of the gun.</param>
    /// <param name="reload">What its reload does right now.</param>
    /// <param name="low">How far it is lowered to be changed for another gun, from 0 to 1.</param>
    /// <param name="deltaSeconds">Length of the step.</param>
    public BoneTransform Update(PlayerWeapon weapon, in ReloadMotion reload, float low, float deltaSeconds)
    {
        WeaponDefinition gun = weapon.Definition;
        bool isPistol = gun.Feed == WeaponFeed.Pistol;
        float Pick(float pistol, float rifle) => isPistol ? pistol : rifle;
        Vector3 gripPoint = isPistol ? PistolGrip : RifleGrip;
        low = Ramp(low, 0f, 1f);
        float aim = weapon.Aim;
        float hip = 1f - aim;
        float motion = weapon.Motion;
        (float sway, float middle) = MathF.SinCos(weapon.Bob * SwingsPerStride);
        // Like a pendulum, lowest halfway between the sides.
        float swing = motion * hip * ((middle * middle) - (sway * sway));
        float breath = MathF.Sin(weapon.Seconds * 1.7f) * (1f - motion) * (1f - (0.7f * aim));
        float lift = reload.Lift;
        float seat = reload.Seat;
        float rack = reload.Rack;
        float snap = reload.Snap;
        float sight = gun.SightHeight - Pick(0.1f, 0.11f);
        Vector2 lag = weapon.Lag;

        Vector3 raise;
        Vector3 over;
        if (isPistol)
        {
            // It comes up beside the middle, its grip open to the left hand.
            var rolled = new Vector3(0.3f, 0.55f, -0.75f);
            raise = Hang(rolled, gripPoint, new Vector3(0.22f, -0.12f, -0.7f)) - new Vector3(0.215f, -sight - 0.146f, 0f);
            over = rolled - new Vector3(0f, 0.185f, -0.045f);
        }
        else
        {
            // The muzzle goes up to the left and the magazine well turns towards the player. A belt gun and a tube are
            // loaded lower.
            float deep = gun.Feed == WeaponFeed.Magazine ? 1f : 0.35f;
            Vector3 rolled = Vector3.Lerp(new Vector3(0.085f, 0.45f, -0.5f), new Vector3(0.6f, 0.52f, -0.62f), deep);
            Vector3 heldAt = Vector3.Lerp(new Vector3(0.255f, -0.46f, -0.5f), new Vector3(0.24f, -0.4f, -0.6f), deep);
            raise = Hang(rolled, gripPoint, heldAt) - new Vector3(0.21f, -sight - 0.135f, 0f);
            over = rolled - new Vector3(0f, 0.115f, -0.045f) - new Vector3(0f, 0f, 0.3f * reload.Fling / MathF.Max(0.1f, lift));
        }

        var place = new Vector3(
            ((Pick(0.215f, 0.21f) + (sway * SwingWidth * motion)) * hip) + (raise.X * lift) + (lag.X * 0.12f),
            -sight - (Pick(0.146f, 0.135f) * hip) - (SwingDepth * swing) + (raise.Y * lift) + (0.0025f * breath) + (Pick(0.035f, 0.014f) * seat),
            (raise.Z * lift) + (0.03f * rack) - (0.02f * snap));
        var turn = new Vector3(
            (over.X * lift) + lag.Y + (Pick(0.05f, 0.03f) * seat) + (0.04f * rack) - (0.05f * snap),
            (Pick(0.185f, 0.115f) * hip) + (over.Y * lift) + lag.X,
            (-0.045f * hip) + (over.Z * lift) + (0.04f * motion * sway * hip) - (0.07f * weapon.Strafe * hip) + (0.005f * breath * hip));

        // Move both hands with the rifle and leave the sights and reload paths clear.
        float carry = weapon.Carry * hip * (1f - lift);
        place.Y -= 0.028f * carry;
        turn += new Vector3(-0.115f, 0.12f, -0.10f) * carry;

        // Close to a wall it points up beside the head, where it needs no room ahead.
        float near = weapon.WallRaise * (2f - weapon.WallRaise) * (1f - low);
        Vector3 beside = isPistol ? new Vector3(0.13f, -0.19f, -0.3f) : new Vector3(0.23f, -0.55f, -0.31f);
        Vector3 up = isPistol ? new Vector3(1.2f, 0.1f, -0.7f) : new Vector3(1.42f, 0.05f, -0.3f);
        Vector3 grip = Vector3.Lerp(place - Hang(turn, gripPoint, Vector3.Zero), beside, near);
        turn = Vector3.Lerp(turn, up, near);
        place = Hang(turn, gripPoint, grip);

        // The gun has weight: it follows its place smoothly. Only the kick and the way down act at once.
        if (_isFresh)
        {
            _place.Snap(place);
            _turn.Snap(turn);
            _isFresh = false;
        }

        place = _place.MoveTo(place, Quickness, deltaSeconds);
        turn = _turn.MoveTo(turn, Quickness, deltaSeconds);
        Vector3 punch = weapon.Punch;
        Quaternion rotation = Euler(turn + new Vector3(punch.Y - (0.6f * low), 0.3f * punch.Z, punch.Z + (0.35f * low)));
        Vector3 offset = isPistol ? PistolOffset : RifleOffset;
        return new BoneTransform(place + new Vector3(0.04f * low, -0.36f * low, punch.X) + Vector3.Transform(offset, rotation), rotation, 1f);
    }

    /// <summary>
    /// Where the gun hangs so that <paramref name="gripPoint"/> on it is at <paramref name="grip"/> with this turn.
    /// </summary>
    private static Vector3 Hang(Vector3 turn, Vector3 gripPoint, Vector3 grip) => grip - Vector3.Transform(gripPoint, Euler(turn));
}
