using System.Numerics;

namespace Dustline.Engine.Scene;

/// <summary>
/// Data-driven placement of a 3D prop model in world meters, parsed from a level descriptor (<c>prop</c> record).
/// </summary>
/// <param name="ModelId">Logical model identifier without extension (for example <c>old_military_crate</c>).</param>
/// <param name="Position">World translation (X, Y, Z) in meters.</param>
/// <param name="UniformScale">Uniform scale multiplier.</param>
/// <param name="YawRadians">Counter-clockwise rotation around +Y in radians (<see cref="Matrix4x4.CreateRotationY(float)"/>).</param>
public readonly record struct PropPlacement(
    string ModelId,
    Vector3 Position,
    float UniformScale,
    float YawRadians)
{
    /// <summary>
    /// Computes the row-major world transformation matrix (<c>Scale * RotationY * Translation</c>)
    /// matching the original Dustline level conventions.
    /// </summary>
    public Matrix4x4 CreateWorldMatrix() =>
        Matrix4x4.CreateScale(UniformScale)
        * Matrix4x4.CreateRotationY(YawRadians)
        * Matrix4x4.CreateTranslation(Position);
}
