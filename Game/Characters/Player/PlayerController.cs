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
    // From standing to walking takes a tenth of a second.
    private const float AccelerationMetersPerSecondSquared = 40f;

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
        if (input.CrouchPressed && !busy && Sprint > 0.75f && Speed > Settings.MovementSpeedMetersPerSecond)
        {
            _slideDirection = Vector2.Normalize(_travel);
            _slideLeft = Settings.SlideSeconds;
            _slideSpeed = Speed;
        }

        bool low = input.Crouch || IsSliding || (_stance > 0f &&
            collisionWorld.IsBlocked(Position, Settings.CollisionRadiusMeters, Settings.StandingHeightMeters));
        _stance = Math.Clamp(_stance + ((low ? 1f : -1f) * deltaSeconds / 0.2f), 0f, 1f);
        bool run = input.Sprint && input.MoveAxes.Y > 0f && !busy && !low && _stance == 0f;
        Sprint = run ? MathF.Min(1f, Sprint + (deltaSeconds / 0.25f)) : 0f;

        Vector2 direction = ((Forward * input.MoveAxes.Y) + (PlanarOrientation.GetRight(YawRadians) * input.MoveAxes.X))
            / MathF.Max(1f, input.MoveAxes.Length());
        float walk = float.Lerp(Settings.MovementSpeedMetersPerSecond, Settings.AimingSpeedMetersPerSecond, aim);
        float speed = float.Lerp(float.Lerp(walk, Settings.SprintSpeed, Sprint), Settings.CrouchSpeed, _stance);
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
        _travel = Position - before;
        Speed = _travel.Length() / deltaSeconds;
        if (Speed < _velocity.Length() * 0.5f)
        {
            _slideLeft = 0f;
            Sprint = 0f;
        }
    }

    private Vector2 _travel;
    private Vector2 _velocity;
    private Vector2 _slideDirection;
    private float _slideSpeed;
    private float _slideLeft;
    private float _stance;

    public bool IsSliding => _slideLeft > 0f;
    public bool IsCrouched => _stance > 0.5f;
    public float Sprint { get; private set; }
    public float Speed { get; private set; }
    private float Drop => _stance * 0.6f;
    public float EyeHeightMeters => Settings.EyeHeightMeters - Drop;
    /// <summary>Moves by this much without a step of their own, as when somebody stands in the way.</summary>
    public void Push(Vector2 by, CollisionWorld collisionWorld) => Position = collisionWorld.ResolveHorizontalMovement(
        Position, by, Settings.CollisionRadiusMeters, Settings.StandingHeightMeters - Drop);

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
        _stance = _slideLeft = Speed = Sprint = 0f;
        _travel = _velocity = Vector2.Zero;
    }

    /// <summary>Turns the view, by the mouse or by the recoil of a gun.</summary>
    public void Turn(float yawRadians, float pitchRadians)
    {
        YawRadians += yawRadians;
        PitchRadians = Math.Clamp(PitchRadians + pitchRadians, -Settings.PitchLimitRadians, Settings.PitchLimitRadians);
    }
}
