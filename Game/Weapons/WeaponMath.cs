using System.Numerics;

namespace Dustline.Game.Weapons;

/// <summary>Small curves the moving parts of a weapon share.</summary>
internal static class WeaponMath
{
    /// <summary>Rises smoothly from 0 at <paramref name="from"/> to 1 at <paramref name="to"/>.</summary>
    public static float Ramp(float value, float from, float to)
    {
        float t = Math.Clamp((value - from) / (to - from), 0f, 1f);
        return t * t * (3f - (2f * t));
    }

    /// <summary>The part of a way that is covered in one step at this rate, the same at every frame rate.</summary>
    public static float Ease(float rate, float deltaSeconds) => 1f - MathF.Exp(-rate * deltaSeconds);

    /// <summary>Turns about X, then Y, then Z, each about the axes the last one left.</summary>
    public static Quaternion Euler(Vector3 radians) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, radians.X)
        * Quaternion.CreateFromAxisAngle(Vector3.UnitY, radians.Y)
        * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, radians.Z);
}

/// <summary>A value that follows its goal with weight and never overshoots, the same at every frame rate.</summary>
internal struct Follower
{
    private Vector3 _at;
    private Vector3 _speed;

    public void Snap(Vector3 goal)
    {
        _at = goal;
        _speed = Vector3.Zero;
    }

    public Vector3 MoveTo(Vector3 goal, float quickness, float deltaSeconds)
    {
        Vector3 off = _at - goal;
        float fade = MathF.Exp(-quickness * deltaSeconds);
        Vector3 push = _speed + (off * quickness);
        _at = goal + ((off + (push * deltaSeconds)) * fade);
        _speed = (_speed - (push * quickness * deltaSeconds)) * fade;
        return _at;
    }
}
