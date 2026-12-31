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
    /// <summary>Sideways and backwards.</summary>
    public float SideSpeed { get; init; } = 4.9f;

    public float CrouchSpeed { get; init; } = 1.6f;
    public float SlideSeconds { get; init; } = 0.6f;

    /// <summary>Walking speed behind the sights and with Shift.</summary>
    public float AimingSpeedMetersPerSecond { get; init; } = 2.7f;

    /// <summary>How far the view tips up and down, in radians.</summary>
    public float PitchLimitRadians { get; init; } = 1.25f;

    /// <summary>The player runs unless they ask for less. Speeds measured in the game this run is modelled on.</summary>
    public static PlayerMovementSettings Default => new(
        MovementSpeedMetersPerSecond: 6.2f,
        CollisionRadiusMeters: 0.3f,
        StandingHeightMeters: 1.8f,
        EyeHeightMeters: 1.65f,
        DefaultSpawnPosition: new Vector2(0f, 26f));
}
