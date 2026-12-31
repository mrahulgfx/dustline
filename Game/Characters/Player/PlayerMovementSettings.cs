using System.Numerics;

namespace Dustline.Game.Characters.Player;

/// <summary>
/// Gameplay tuning parameters for first-person player locomotion and collision volume.
/// </summary>
public readonly record struct PlayerMovementSettings(
    float MovementSpeedMetersPerSecond,
    float CollisionRadiusMeters,
    float StandingHeightMeters,
    float EyeHeightMeters,
    Vector2 DefaultSpawnPosition)
{
    public float SprintSpeed { get; init; } = 5.6f;
    public float CrouchSpeed { get; init; } = 1.6f;
    public float SlideSeconds { get; init; } = 0.6f;

    /// <summary>Walking speed behind the sights.</summary>
    public float AimingSpeedMetersPerSecond { get; init; } = 2.7f;

    /// <summary>How far the view tips up and down, in radians.</summary>
    public float PitchLimitRadians { get; init; } = 1.25f;

    /// <summary>Default tactical walking parameters for Outpost 07.</summary>
    public static PlayerMovementSettings Default => new(
        MovementSpeedMetersPerSecond: 4.0f,
        CollisionRadiusMeters: 0.3f,
        StandingHeightMeters: 1.8f,
        EyeHeightMeters: 1.65f,
        DefaultSpawnPosition: new Vector2(0f, 26f));
}
