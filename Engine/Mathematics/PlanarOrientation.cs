using System.Numerics;

namespace Dustline.Engine.Mathematics;

/// <summary>
/// Horizontal orientation helpers for Dustline's right-handed Y-up coordinate system.
/// </summary>
/// <remarks>
/// World coordinates use meters: +X is right, +Y is up, and -Z is forward when yaw is 0 radians.
/// Positive yaw rotates clockwise when viewed from above (+Y), turning from -Z toward +X.
/// Planar <see cref="Vector2"/> positions store (X, Z) on the horizontal ground plane.
/// </remarks>
public static class PlanarOrientation
{
    /// <summary>
    /// Returns the unit horizontal forward vector (X, Z) for the given yaw angle in radians.
    /// </summary>
    public static Vector2 GetForward(float yawRadians) =>
        new(MathF.Sin(yawRadians), -MathF.Cos(yawRadians));

    /// <summary>
    /// Returns the unit horizontal right vector (X, Z) perpendicular to <see cref="GetForward"/>.
    /// </summary>
    public static Vector2 GetRight(float yawRadians) =>
        new(MathF.Cos(yawRadians), MathF.Sin(yawRadians));

    /// <summary>
    /// Returns the 3D unit forward vector (X, 0, Z) on the horizontal plane.
    /// </summary>
    public static Vector3 GetForward3D(float yawRadians) =>
        new(MathF.Sin(yawRadians), 0f, -MathF.Cos(yawRadians));
}
