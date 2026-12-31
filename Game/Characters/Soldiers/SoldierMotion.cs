using System.Numerics;

namespace Dustline.Game.Characters.Soldiers;

/// <summary>What a soldier does during one step. The rig works out speed and direction from how the place changes.</summary>
/// <param name="Position">Where the soldier stands, in world meters.</param>
/// <param name="YawRadians">Heading: 0 faces +Z, positive turns toward +X.</param>
public readonly record struct SoldierMotion(Vector3 Position, float YawRadians)
{
    /// <summary>Aims this far down (positive) or up in radians. Null carries the rifle low.</summary>
    public float? AimPitchRadians { get; init; }

    /// <summary>Down on a knee, or creeping if the soldier moves.</summary>
    public bool Crouch { get; init; }

    /// <summary>World point the head turns to, as far as a neck allows.</summary>
    public Vector3? LookAt { get; init; }

    /// <summary>How far the free right hand is raised to make a point, from 0 to 1. Only for empty hands.</summary>
    public float Gesture { get; init; }

    /// <summary>How freshly the soldier was hit, from 1 down to 0.</summary>
    public float Flinch { get; init; }

    /// <summary>How freshly their rifle fired, from 1 down to 0.</summary>
    public float Kick { get; init; }

    /// <summary>Seconds until the rifle is loaded again, from <see cref="SoldierRig.ReloadSeconds"/> down to 0.</summary>
    public float ReloadLeft { get; init; }

    /// <summary>Set while they reel from a hit they survive. Nobody aims or loads meanwhile.</summary>
    public SoldierStagger? Stagger { get; init; }

    /// <summary>Set once the soldier is hit for good. Everything else but the place is then ignored.</summary>
    public SoldierFall? Fall { get; init; }
}

/// <summary>Reeling from a hit.</summary>
/// <param name="Push">Unit direction the hit pushes in the soldier's own space: to the left, and forwards.</param>
/// <param name="Seconds">Time since the hit.</param>
public readonly record struct SoldierStagger(Vector2 Push, float Seconds);

/// <summary>A fall under way.</summary>
/// <param name="Death">Which way they go down.</param>
/// <param name="Seconds">Time since the hit.</param>
/// <param name="Room">How much of its way over the ground there is room for, from 0 to 1.</param>
public readonly record struct SoldierFall(SoldierDeath Death, float Seconds, float Room = 1f);

/// <summary>The recorded deaths, named after where the shot came from, in the order of the movement file.</summary>
public enum SoldierDeath
{
    Front = 0,
    FrontHead = 1,
    Back = 2,
    BackHead = 3,
    Right = 4,
    Crouching = 5
}
