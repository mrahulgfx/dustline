using Dustline.Engine.Core;
using Dustline.Game.Characters.Player;

namespace Dustline.Game.Configuration;

/// <summary>
/// Look and locomotion configuration loaded from <c>Config/Input.json</c>.
/// </summary>
public sealed class InputConfig
{
    public float MouseSensitivityRadiansPerPixel { get; init; } = 0.0021f;
    public float KeyboardTurnSpeedRadiansPerStep { get; init; } = 0.035f;

    public float SprintSpeed { get; init; } = PlayerMovementSettings.Default.SprintSpeed;
    public float CrouchSpeed { get; init; } = PlayerMovementSettings.Default.CrouchSpeed;
    public float SlideSeconds { get; init; } = PlayerMovementSettings.Default.SlideSeconds;

    public void Validate(string filePath)
    {
        if (!(SprintSpeed > PlayerMovementSettings.Default.MovementSpeedMetersPerSecond && SprintSpeed <= 8f))
            throw new ConfigurationValidationException(filePath, "SprintSpeed", "Must exceed walking speed and be at most 8 m/s.");
        if (!(CrouchSpeed > 0f && CrouchSpeed <= PlayerMovementSettings.Default.AimingSpeedMetersPerSecond))
            throw new ConfigurationValidationException(filePath, "CrouchSpeed", "Must be positive and at most aiming speed.");
        if (!(SlideSeconds is >= 0.2f and <= 1f))
            throw new ConfigurationValidationException(filePath, "SlideSeconds", "Must be within 0.2 to 1 second.");

        if (!float.IsFinite(MouseSensitivityRadiansPerPixel)
            || MouseSensitivityRadiansPerPixel is <= 0f or > 0.1f)
        {
            throw new ConfigurationValidationException(
                filePath,
                nameof(MouseSensitivityRadiansPerPixel),
                $"Value {MouseSensitivityRadiansPerPixel} must be finite and within (0, 0.1].");
        }

        if (!float.IsFinite(KeyboardTurnSpeedRadiansPerStep)
            || KeyboardTurnSpeedRadiansPerStep is <= 0f or > 0.5f)
        {
            throw new ConfigurationValidationException(
                filePath,
                nameof(KeyboardTurnSpeedRadiansPerStep),
                $"Value {KeyboardTurnSpeedRadiansPerStep} must be finite and within (0, 0.5].");
        }
    }
}
