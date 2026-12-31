using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Game.Audio;
using static Dustline.Game.Weapons.WeaponMath;

namespace Dustline.Game.Weapons;

/// <summary>
/// The workings of the gun in the player's hands: trigger, ammunition, reloading, spread and recoil. Knows nothing
/// about models or what a bullet meets.
/// </summary>
/// <remarks>The numbers are the approved ones of <c>GameInRust/native/src/game.rs</c>.</remarks>
public sealed class PlayerWeapon
{
    // A mouse pixel in the recorded feel of the gun's lag, in radians of view.
    private const float RadiansPerLagPixel = 0.0021f;
    private const float DryFireSeconds = 0.3f;
    private const float BurstEndsAfterSeconds = 0.22f;
    private const float ClimbSettlesAfterSeconds = 0.03f;
    private const float MostClimbRadians = 0.12f;
    private const int SpringStepsPerSecond = 240;

    private readonly Random _dice;
    private float _cooldown;
    private float _reloadLeft;
    private float _time;
    private Vector3 _punchSpeed;
    private Vector2 _push;
    private bool _pressed;

    internal SoundCues? Sounds { get; set; }

    public PlayerWeapon(WeaponDefinition definition, int seed = 7)
    {
        Definition = definition;
        Magazine = definition.MagazineCapacity;
        Reserve = definition.ReserveRounds;
        _dice = new Random(seed);
    }

    public WeaponDefinition Definition { get; }

    /// <summary>Puts away rounds that were found.</summary>
    public void AddReserve(int rounds) => Reserve += rounds;

    /// <summary>Rounds in the gun, with the one in the chamber.</summary>
    public int Magazine { get; private set; }

    /// <summary>Rounds in the pouches.</summary>
    public int Reserve { get; private set; }

    public bool IsReloading => _reloadLeft > 0f;

    /// <summary>Whether the reload under way began with an empty gun.</summary>
    public bool IsDry { get; private set; }

    /// <summary>How far the reload is, from 0 to 1. 0 while there is none.</summary>
    public float ReloadPart => IsReloading ? 1f - (_reloadLeft / ReloadSeconds) : 0f;

    /// <summary>The way of the gun from the hip (0) to the eye (1).</summary>
    public float Aim { get; private set; }

    /// <summary>How much the player walks, from 0 to 1.</summary>
    public float Motion { get; private set; }

    /// <summary>How far they step to the side, right is positive.</summary>
    public float Strafe { get; private set; }

    /// <summary>The round of steps in radians: one footfall every half.</summary>
    public float Bob { get; private set; }

    /// <summary>Pointing up beside the head because a wall leaves no room ahead, from 0 to 1.</summary>
    public float WallRaise { get; private set; }

    /// <summary>1 the moment a shot falls, gone a tenth of a second later.</summary>
    public float Recoil { get; private set; }

    /// <summary>The jolt of the camera after a shot, from 1 to 0.</summary>
    public float Shake { get; private set; }

    /// <summary>How the gun jumps in the hands: back in units, up and over in radians.</summary>
    public Vector3 Punch { get; private set; }

    /// <summary>How the gun hangs behind the view as it turns, in radians: yaw and pitch.</summary>
    public Vector2 Lag { get; private set; }

    /// <summary>How the sights wander around where the player looks, in radians: yaw to the left, and pitch.</summary>
    public Vector2 Drift { get; private set; }

    /// <summary>Muzzle climb that settles back once the trigger is let go, in radians.</summary>
    public float ClimbLeft { get; private set; }

    /// <summary>Shots of the burst under way.</summary>
    public int Burst { get; private set; }

    /// <summary>What recoil turns the player's view by in this step, in radians: yaw to the right, and pitch.</summary>
    public Vector2 ViewKick { get; private set; }

    /// <summary>Seconds this weapon has been held, for slow breathing.</summary>
    public float Seconds => _time;

    /// <summary>How far a shot may go astray, in radians. The crosshair opens by the same angle.</summary>
    public float Spread
    {
        get
        {
            float hip = 0.005f + (0.013f * Motion) + (0.0018f * Math.Min(Burst, 6));
            float aimed = (Burst == 0 ? 0f : 0.0003f) + (0.0035f * Motion);
            return float.Lerp(hip, aimed, Ramp(Aim, 0.5f, 0.8f)) * MathF.Sqrt(Definition.Climb);
        }
    }

    private float ReloadSeconds => Definition.ReloadSeconds * (IsDry ? Definition.EmptyReloadFactor : 1f);

    /// <summary>Advances the gun by one step. Returns whether a shot falls.</summary>
    /// <param name="input">Trigger, sights, reload, movement and look input of this step.</param>
    /// <param name="deltaSeconds">Length of the step.</param>
    /// <param name="isBlocked">Whether a wall is so close ahead that the gun has no room.</param>
    /// <param name="pace">Actual walking speed relative to a normal step, zero during a slide.</param>
    /// <param name="carry">Amount to lower the rifle while sprinting or sliding.</param>
    public bool Update(in MovementInputState input, float deltaSeconds, bool isBlocked = false, float? pace = null, float carry = 0f)
    {
        _time += deltaSeconds;
        Carry += (carry - Carry) * Ease(12f, deltaSeconds);
        Follow(input, deltaSeconds, isBlocked, pace ?? (input.MoveAxes == Vector2.Zero ? 0f : 1f));
        Settle(deltaSeconds);
        AdvanceReload(deltaSeconds);

        _pressed |= input.FirePressed;
        bool trigger = _pressed || (Definition.Automatic && input.Fire);
        bool isEmpty = Magazine == 0;
        if (!IsReloading && (input.ReloadPressed || (trigger && isEmpty)) && Magazine < Definition.MagazineCapacity && Reserve > 0)
        {
            if (trigger && isEmpty && _cooldown <= 0f)
            {
                Sounds?.Play("empty", 0.6f);
            }

            Sounds?.Play("mag_release", 0.5f);
            IsDry = isEmpty;
            _reloadLeft = ReloadSeconds;
            _pressed = false;
            return false;
        }

        if (!trigger || IsReloading || _cooldown > 0f || WallRaise > 0.5f)
        {
            // A click during a reload or against a wall is not saved up for later.
            _pressed &= !IsReloading && WallRaise <= 0.5f;
            return false;
        }

        _pressed = false;
        if (isEmpty)
        {
            Sounds?.Play("empty", 0.6f);
            _cooldown = DryFireSeconds;
            return false;
        }

        Shoot(deltaSeconds);
        return true;
    }

    /// <summary>A direction for this shot in the space of the view, somewhere within the spread.</summary>
    public Vector3 NextShotDirection()
    {
        float wide = Spread * MathF.Sqrt(_dice.NextSingle());
        (float sin, float cos) = MathF.SinCos(_dice.NextSingle() * MathF.Tau);
        return Vector3.Normalize(new Vector3(wide * cos, wide * sin, -1f));
    }

    public float Carry { get; private set; }

    private void Follow(in MovementInputState input, float deltaSeconds, bool isBlocked, float pace)
    {
        bool moves = pace > 0.001f;
        Motion += (MathF.Min(1f, pace) - Motion) * Ease(12f, deltaSeconds);
        Strafe += ((moves ? input.MoveAxes.X : 0f) - Strafe) * Ease(7f, deltaSeconds);
        if (moves)
        {
            Bob += deltaSeconds * 9.2f * pace;
        }

        Aim += ((input.Aim && !IsReloading ? 1f : 0f) - Aim) * Ease(Definition.AimSpeed, deltaSeconds);
        WallRaise += ((isBlocked ? 1f : 0f) - WallRaise) * Ease(10f, deltaSeconds);

        Vector2 pixels = new Vector2(input.TurnDeltaRadians, -input.PitchDeltaRadians) / RadiansPerLagPixel;
        Vector2 pull = Vector2.Clamp(pixels * -0.0015f, new Vector2(-0.07f, -0.05f), new Vector2(0.07f, 0.05f))
            * (Aim > 0.5f ? 0.35f : 1f);
        Lag += (pull - Lag) * Ease(12f, deltaSeconds);

        float sway = Aim * 0.0011f * (1f + Motion);
        var wander = new Vector2(
            MathF.Sin(_time * 0.83f) + (0.4f * MathF.Sin(_time * 2.1f)),
            (0.8f * MathF.Sin(_time * 1.31f)) + (0.35f * MathF.Sin(_time * 2.9f)));
        Drift += ((wander * sway) - Drift) * Ease(6f, deltaSeconds);
    }

    private void Settle(float deltaSeconds)
    {
        _cooldown -= deltaSeconds;
        Recoil = MathF.Max(0f, Recoil - (deltaSeconds * 10f));
        Shake = MathF.Max(0f, Shake - (deltaSeconds * 9f));
        if (_cooldown < -BurstEndsAfterSeconds)
        {
            Burst = 0;
        }

        // A spring in steps so small that every frame rate shows the same swing.
        int steps = Math.Max(1, (int)MathF.Ceiling(deltaSeconds * SpringStepsPerSecond));
        float step = deltaSeconds / steps;
        for (int i = 0; i < steps; i++)
        {
            _punchSpeed += ((Punch * -190f) - (_punchSpeed * 17f)) * step;
            Punch += _punchSpeed * step;
        }

        // What a shot does to the view reaches it over a few frames, and most of the climb comes down again.
        Vector2 now = _push * Ease(45f, deltaSeconds);
        _push -= now;
        float back = _cooldown < -ClimbSettlesAfterSeconds ? ClimbLeft * Ease(7f, deltaSeconds) : 0f;
        ClimbLeft -= back;
        ViewKick = now - new Vector2(0f, back);
    }

    /// <summary>Pulling the mouse down against the climb leaves less of it to settle.</summary>
    public void CounterClimb(float downRadians) => ClimbLeft = MathF.Max(0f, ClimbLeft - MathF.Max(0f, downRadians));

    private void AdvanceReload(float deltaSeconds)
    {
        if (!IsReloading)
        {
            return;
        }

        // The recordings lead hand contact by 60 ms (game.rs).
        void At(float part, string name)
        {
            float left = ((1f - part) * ReloadSeconds) + 0.06f;
            if (_reloadLeft > left && _reloadLeft - deltaSeconds <= left)
            {
                Sounds?.Play(name, 0.6f, 1.07f);
            }
        }

        At(IsDry ? 0.075f : 0.235f, "mag_out");
        At(IsDry ? 0.66f : 0.7f, "mag_in");
        if (IsDry)
        {
            At(0.82f, "bolt");
        }

        _reloadLeft -= deltaSeconds;
        if (_reloadLeft > 0f)
        {
            return;
        }

        _reloadLeft = 0f;
        // A round still in the chamber stays there on top of the new magazine.
        int room = Definition.MagazineCapacity + (IsDry ? 0 : 1) - Magazine;
        int count = Math.Min(room, Reserve);
        Reserve -= count;
        Magazine += count;
    }

    private void Shoot(float deltaSeconds)
    {
        Magazine--;
        // The next shot is due an interval after this one was, not after the step it fell into.
        float late = _cooldown > -deltaSeconds ? _cooldown : 0f;
        _cooldown = Definition.SecondsPerShot + late;
        Recoil = 1f;
        Shake = 1f;

        // The first shots of a burst climb hardest; then the gun settles into pulling sideways.
        ReadOnlySpan<float> hardness = [0.85f, 1.15f, 1.2f, 1f];
        float rise = (Aim > 0.5f ? 0.007f : 0.014f) * Definition.Climb * hardness[Math.Min(Burst, 3)];
        float pull = Definition.Pull[Burst % Definition.Pull.Length];
        Burst++;
        ClimbLeft = MathF.Min(MostClimbRadians, ClimbLeft + (rise * 0.7f));
        float roll = (_dice.NextSingle() - 0.5f) * 2.4f;
        _punchSpeed += new Vector3(1.9f, 1.2f, roll) * (MathF.Sqrt(Definition.Climb) * (1f - (0.45f * Aim)));
        float aside = pull - ((_dice.NextSingle() - 0.5f) * 0.5f);
        _push += new Vector2(aside * (Aim > 0.5f ? 0.0045f : 0.009f), rise);
    }
}
