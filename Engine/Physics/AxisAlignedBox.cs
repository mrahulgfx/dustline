using System.Numerics;

namespace Dustline.Engine.Physics;

/// <summary>
/// Immutable 3D axis-aligned bounding box in world meters.
/// </summary>
/// <param name="Min">Minimum corner (X, Y, Z) in meters.</param>
/// <param name="Max">Maximum corner (X, Y, Z) in meters.</param>
public readonly record struct AxisAlignedBox(Vector3 Min, Vector3 Max)
{
    /// <summary>
    /// Tests whether this box overlaps an upright character column rooted at the local ground height.
    /// </summary>
    /// <param name="horizontalPosition">Character center (X, Z) on the horizontal plane in meters.</param>
    /// <param name="columnRadiusMeters">Horizontal collision radius in meters.</param>
    /// <param name="columnHeightMeters">Character standing height in meters.</param>
    /// <param name="groundY">Elevation of the feet in world metres.</param>
    /// <returns><c>true</c> if the expanded box volume overlaps the character column.</returns>
    public bool IntersectsVerticalColumn(
        Vector2 horizontalPosition,
        float columnRadiusMeters,
        float columnHeightMeters, float groundY = 0f)
    {
        // Planar Vector2 stores horizontal ground coordinates as (X, Z).
        float worldX = horizontalPosition.X;
        float worldZ = horizontalPosition.Y;

        return Min.Y < groundY + columnHeightMeters
            && Max.Y > groundY
            && worldX > Min.X - columnRadiusMeters
            && worldX < Max.X + columnRadiusMeters
            && worldZ > Min.Z - columnRadiusMeters
            && worldZ < Max.Z + columnRadiusMeters;
    }
}
