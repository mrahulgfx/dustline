using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Mathematics;
using Dustline.Engine.Physics;

namespace Dustline.Game.Characters.Player;

/// <summary>
/// Simulates first-person horizontal player locomotion against a <see cref="CollisionWorld"/>.
/// Independent of rendering, windowing, and platform input APIs.
/// </summary>
public sealed class PlayerController
{
    // From standing to running takes a fifth of a second.
    private const float AccelerationMetersPerSecondSquared = 31f;
    private const float StepsPerSecond = 2.86f;
    // Slower walkers take shorter steps, not only fewer.
    private const float RhythmPower = 0.35f;
    // In every second step the body sinks into the stride before it pushes on. Parts of two steps.
    private const float SinksFrom = 0.195f;
    private const float SinksUntil = 0.415f;
    private const float SinkingSpeed = 0.8f;
    // Whoever stands has a foot in the air soon: the first footfall comes after 0.08 seconds.
    private const float StrideAtRest = MathF.Tau - 0.7f;
    private const float RestsAfterSeconds = 0.3f;
    private const float ShoveMetersPerSecond = 3.2f;
    // 1.2 meters high and back down in 0.73 seconds: enough for a crate or a road barrier.
    private const float JumpMetersPerSecond = 6.57f;
    private const float FallsMetersPerSecondSquared = 18f;
    // Two surfaces that meet are not in each other's way.
    private const float SkinMeters = 0.02f;
    // The knees give with the speed of the fall and straighten like a spring that does not swing.
    private const float KneeStiffness = 14f;
    private const float KneesTakeOfFall = 0.95f;

    public PlayerController(PlayerMovementSettings settings, Vector2? spawnPosition = null, float initialYawRadians = 0f)
    {
        Settings = settings;
        _startPosition = spawnPosition ?? settings.DefaultSpawnPosition;
        _startYawRadians = initialYawRadians;
        Reset();
    }

    private readonly Vector2 _startPosition;
    private readonly float _startYawRadians;

    public PlayerMovementSettings Settings { get; }

    /// <summary>Current horizontal position (X, Z) in world meters.</summary>
    public Vector2 Position { get; private set; }

    /// <summary>Current horizontal look yaw in radians.</summary>
    public float YawRadians { get; private set; }

    /// <summary>Current vertical look angle in radians. Positive looks up.</summary>
    public float PitchRadians { get; private set; }

    /// <summary>Unit horizontal forward direction (X, Z).</summary>
    public Vector2 Forward => PlanarOrientation.GetForward(YawRadians);

    /// <summary>
    /// Advances player orientation and horizontal position by one fixed simulation step.
    /// </summary>
    /// <param name="input">Movement and look input for this step.</param>
    /// <param name="deltaSeconds">Length of the step.</param>
    /// <param name="collisionWorld">What stops the player.</param>
    /// <param name="aim">How far the gun is up at the eye, from 0 to 1.</param>
    public void Update(MovementInputState input, float deltaSeconds, CollisionWorld collisionWorld, float aim = 0f)
    {
        ArgumentNullException.ThrowIfNull(collisionWorld);

        Turn(input.TurnDeltaRadians, input.PitchDeltaRadians);

        if (deltaSeconds <= 0f) return;

        bool busy = input.Aim || input.Fire || input.FirePressed || input.ReloadPressed || aim > 0.05f;
        if (input.CrouchPressed && !busy && input.MoveAxes.Y > 0f && Speed > Settings.SideSpeed)
        {
            _slideDirection = Vector2.Normalize(_travel);
            _slideLeft = Settings.SlideSeconds;
            _slideSpeed = Speed;
        }

        bool low = input.Crouch || IsSliding || (_stance > 0f &&
            collisionWorld.IsBlocked(Position, Settings.CollisionRadiusMeters, Settings.StandingHeightMeters, LiftMeters + SkinMeters));
        if (input.JumpPressed && !IsInAir && !low && _stance == 0f)
        {
            (IsInAir, _rise) = (true, JumpMetersPerSecond);
        }

        float feet = collisionWorld.GroundHeight(Position) + LiftMeters;
        _stance = Math.Clamp(_stance + ((low ? 1f : -1f) * deltaSeconds / 0.2f), 0f, 1f);

        Vector2 axes = input.MoveAxes / MathF.Max(1f, input.MoveAxes.Length());
        Vector2 direction = (Forward * axes.Y) + (PlanarOrientation.GetRight(YawRadians) * axes.X);
        float ahead = MathF.Max(0f, axes.Y);
        float run = float.Lerp(Settings.SideSpeed, Settings.MovementSpeedMetersPerSecond, ahead * ahead);
        float upright = float.Lerp(run, Settings.AimingSpeedMetersPerSecond, input.Walk ? 1f : aim);
        float stride = Stride / MathF.Tau % 1f;
        float speed = float.Lerp(upright, Settings.CrouchSpeed, _stance) * (stride is > SinksFrom and < SinksUntil ? SinkingSpeed : 1f);
        if (IsSliding)
        {
            // Preserve momentum even when the player turns to look across the slide.
            direction = _slideDirection;
            speed = float.Lerp(Settings.CrouchSpeed, _slideSpeed, _slideLeft / Settings.SlideSeconds);
            _slideLeft = MathF.Max(0f, _slideLeft - deltaSeconds);
        }

        // A body gathers speed and loses it again. A slide carries its own.
        Vector2 change = (direction * speed) - _velocity;
        float most = AccelerationMetersPerSecondSquared * deltaSeconds;
        _velocity += IsSliding || change.Length() <= most ? change : change * (most / change.Length());

        Vector2 before = Position;
        if (_velocity != Vector2.Zero) Push(_velocity * deltaSeconds, collisionWorld);
        Fall(feet, deltaSeconds, collisionWorld);
        _travel = Position - before;
        Speed = _travel.Length() / deltaSeconds;
        if (Speed < _velocity.Length() * 0.5f)
        {
            _slideLeft = 0f;
        }

        if (!IsSliding && !IsInAir)
        {
            Stride += MathF.PI * StepsPerSecond * MathF.Pow(Speed / Settings.MovementSpeedMetersPerSecond, RhythmPower) * deltaSeconds;
        }

        _rested = Speed == 0f ? _rested + deltaSeconds : 0f;
        if (_rested > RestsAfterSeconds)
        {
            Stride = StrideAtRest;
        }
    }

    /// <summary>Up, down, or along whatever is under the feet.</summary>
    private void Fall(float feet, float deltaSeconds, CollisionWorld world)
    {
        float before = _knees;
        // Solved exactly, so that it is the same however long a step is.
        float swing = (_kneeSpeed + (KneeStiffness * before)) * deltaSeconds;
        float decay = MathF.Exp(-KneeStiffness * deltaSeconds);
        _knees = (before + swing) * decay;
        _kneeSpeed = (_kneeSpeed - (KneeStiffness * swing)) * decay;

        float ground = world.GroundHeight(Position);
        if (!IsInAir)
        {
            // On the ground the feet follow it. Off the edge of a crate they fall.
            float under = LiftMeters == 0f ? ground : world.FloorHeight(Position, Settings.CollisionRadiusMeters, feet + SkinMeters);
            if (under >= feet - SkinMeters || LiftMeters == 0f)
            {
                LiftMeters = MathF.Max(0f, under - ground);
                return;
            }

            (IsInAir, _rise) = (true, 0f);
        }

        float to = feet + (_rise * deltaSeconds) - (0.5f * FallsMetersPerSecondSquared * deltaSeconds * deltaSeconds);
        _rise -= FallsMetersPerSecondSquared * deltaSeconds;
        if (to > feet && world.IsBlocked(Position, Settings.CollisionRadiusMeters, Settings.StandingHeightMeters - Drop, to - ground))
        {
            (to, _rise) = (feet, 0f);
        }

        float floor = world.FloorHeight(Position, Settings.CollisionRadiusMeters, feet + SkinMeters);
        if (to <= floor)
        {
            to = floor;
            IsInAir = false;
            _kneeSpeed -= _rise * KneesTakeOfFall;
            _rise = 0f;
        }

        LiftMeters = MathF.Max(0f, to - ground);
    }

    private float _rise;
    private float _knees;
    private float _kneeSpeed;
    private Vector2 _travel;
    private Vector2 _velocity;
    private Vector2 _slideDirection;
    private float _slideSpeed;
    private float _slideLeft;
    private float _stance;
    private float _rested;

    public bool IsSliding => _slideLeft > 0f;
    public bool IsCrouched => _stance > 0.5f;

    /// <summary>Whether the feet have left whatever they stood on.</summary>
    public bool IsInAir { get; private set; }

    /// <summary>How far the feet are above the ground, in the air or on a crate.</summary>
    public float LiftMeters { get; private set; }

    /// <summary>The round of steps in radians: one footfall at every multiple of pi.</summary>
    public float Stride { get; private set; }
    public float Speed { get; private set; }
    private float Drop => _stance * 0.6f;
    public float EyeHeightMeters => Settings.EyeHeightMeters - Drop - _knees + LiftMeters;
    /// <summary>Moves by this much without a step of their own, as when somebody stands in the way.</summary>
    public void Push(Vector2 by, CollisionWorld collisionWorld) => Position = collisionWorld.ResolveHorizontalMovement(
        Position, by, Settings.CollisionRadiusMeters, Settings.StandingHeightMeters - Drop, LiftMeters > 0f || IsInAir ? LiftMeters + SkinMeters : 0f);

    /// <summary>A hit throws the player off their step. Many at once shove no harder than one.</summary>
    /// <param name="away">Unit direction from where it came.</param>
    public void Shove(Vector2 away)
    {
        float along = Vector2.Dot(_velocity, away);
        _velocity += away * Math.Clamp(ShoveMetersPerSecond - along, 0f, ShoveMetersPerSecond);
    }

    /// <summary>Puts the player somewhere else at once, if there is room.</summary>
    public bool TryStandAt(Vector2 place, float yawRadians, float pitchRadians, CollisionWorld collisionWorld)
    {
        if (!float.IsFinite(yawRadians) || !float.IsFinite(pitchRadians)
            || collisionWorld.IsBlocked(place, Settings.CollisionRadiusMeters, Settings.StandingHeightMeters))
        {
            return false;
        }

        Reset();
        Position = place;
        Turn(yawRadians - YawRadians, pitchRadians);
        return true;
    }

    /// <summary>Back to where they started.</summary>
    public void Reset()
    {
        Position = _startPosition;
        YawRadians = _startYawRadians;
        PitchRadians = 0f;
        _stance = _slideLeft = _rested = Speed = LiftMeters = _rise = _knees = _kneeSpeed = 0f;
        IsInAir = false;
        Stride = StrideAtRest;
        _travel = _velocity = Vector2.Zero;
    }

    /// <summary>Turns the view, by the mouse or by the recoil of a gun.</summary>
    public void Turn(float yawRadians, float pitchRadians)
    {
        YawRadians += yawRadians;
        PitchRadians = Math.Clamp(PitchRadians + pitchRadians, -Settings.PitchLimitRadians, Settings.PitchLimitRadians);
    }
}
