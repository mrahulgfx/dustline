using System.Numerics;

namespace Dustline.Engine.Input;

/// <summary>
/// Platform-agnostic movement, look and weapon input sampled for a simulation step.
/// </summary>
/// <param name="MoveAxes">
/// Planar movement axes where X is strafe (-1 left, +1 right) and Y is longitudinal (-1 backward, +1 forward).
/// </param>
/// <param name="TurnDeltaRadians">
/// Horizontal yaw change in radians for this step. Positive values turn clockwise (right).
/// </param>
public readonly record struct MovementInputState(Vector2 MoveAxes, float TurnDeltaRadians)
{
    /// <summary>Vertical look change in radians for this step. Positive values look up.</summary>
    public float PitchDeltaRadians { get; init; }

    /// <summary>The trigger is held, or was pressed since the last step.</summary>
    public bool Fire { get; init; }

    /// <summary>Whether the trigger went down since the last step.</summary>
    public bool FirePressed { get; init; }

    /// <summary>Looking through the sights.</summary>
    public bool Aim { get; init; }

    /// <summary>Whether a reload was asked for since the last step.</summary>
    public bool ReloadPressed { get; init; }

    /// <summary>A slow, quiet walk instead of the usual run.</summary>
    public bool Walk { get; init; }

    /// <summary>Low stance held.</summary>
    public bool Crouch { get; init; }

    /// <summary>Low stance pressed since the last step.</summary>
    public bool CrouchPressed { get; init; }

    /// <summary>Whether the player jumped off since the last step.</summary>
    public bool JumpPressed { get; init; }

    /// <summary>Whether the hand reached for something since the last step.</summary>
    public bool UsePressed { get; init; }

    /// <summary>Throws a hand grenade.</summary>
    public bool GrenadePressed { get; init; }

    /// <summary>Throws a flashbang.</summary>
    public bool FlashPressed { get; init; }

    /// <summary>Puts the silencer on the gun or takes it off.</summary>
    public bool SilencerPressed { get; init; }

    /// <summary>Whether any key or button went down since the last step, which skips a film.</summary>
    public bool AnyPressed { get; init; }

    /// <summary>The gun asked for since the last step, from 1, or 0 for none.</summary>
    public int WeaponNumber { get; init; }

    /// <summary>How many guns further since the last step, negative for back.</summary>
    public int WeaponSteps { get; init; }

    /// <summary>Neutral input with zero movement and zero turning.</summary>
    public static MovementInputState Zero => new(Vector2.Zero, 0f);
}
