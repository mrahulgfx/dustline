using System.Numerics;
using Dustline.Engine.Animation;

namespace Dustline.Game.Characters.Hands;

/// <summary>
/// How far a palm lies from the place its gun's model gives it: X, Y and Z in millimeters on the real gun, then turns
/// about X, Y and Z in degrees. The editor writes these six numbers into the weapon files.
/// </summary>
public static class PalmOffset
{
    public const int Numbers = 6;
    private const float MostMillimeters = 200f;
    // Meters in one unit of the guns' own space.
    private const float MetersPerUnit = 0.48f;

    public static bool IsValid(float[]? offset) => offset?.Length == Numbers
        && offset.Take(3).All(value => MathF.Abs(value) <= MostMillimeters) && offset.Skip(3).All(value => MathF.Abs(value) <= 180f);

    /// <summary>Moves a palm given in the gun's own space.</summary>
    public static BoneTransform Apply(in BoneTransform palm, float[] offset)
    {
        Vector3 turn = new Vector3(offset[3], offset[4], offset[5]) * (MathF.PI / 180f);
        return palm with
        {
            Translation = palm.Translation + (new Vector3(offset[0], offset[1], offset[2]) * (0.001f / MetersPerUnit)),
            Rotation = Quaternion.Normalize(palm.Rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitX, turn.X)
                * Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn.Y) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn.Z))
        };
    }
}
