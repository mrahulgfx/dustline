using System.Numerics;

namespace Dustline.Engine.Animation;

/// <summary>Geometry for bending arms and legs towards a goal.</summary>
public static class LimbSolver
{
    /// <summary>
    /// Finds the middle joint and the end of a two-part limb. The end falls short of a goal out of reach; nothing stretches.
    /// </summary>
    /// <param name="root">Shoulder or hip.</param>
    /// <param name="goal">Where the wrist or ankle should be.</param>
    /// <param name="upper">Length of the upper part.</param>
    /// <param name="lower">Length of the lower part.</param>
    /// <param name="pole">The way the elbow or knee sticks out.</param>
    public static (Vector3 Middle, Vector3 End) Bend(Vector3 root, Vector3 goal, float upper, float lower, Vector3 pole)
    {
        Vector3 to = goal - root;
        float reach = Math.Clamp(to.Length(), MathF.Abs(upper - lower) + 0.001f, upper + lower - 0.001f);
        Vector3 axis = to.LengthSquared() > 1e-10f ? Vector3.Normalize(to) : -Vector3.UnitY;
        float along = ((upper * upper) - (lower * lower) + (reach * reach)) / (2f * reach);
        Vector3 side = Reject(pole, axis);
        if (side.LengthSquared() < 1e-8f)
        {
            side = Vector3.Cross(axis, MathF.Abs(axis.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ);
        }

        float height = MathF.Sqrt(MathF.Max(0f, (upper * upper) - (along * along)));
        return (root + (axis * along) + (Vector3.Normalize(side) * height), root + (axis * reach));
    }

    /// <summary>The part of <paramref name="vector"/> at right angles to the unit vector <paramref name="axis"/>.</summary>
    public static Vector3 Reject(Vector3 vector, Vector3 axis) => vector - (axis * Vector3.Dot(vector, axis));

    /// <summary>The shortest turn that takes one unit vector to another.</summary>
    public static Quaternion RotationBetween(Vector3 from, Vector3 to)
    {
        float dot = Vector3.Dot(from, to);
        if (dot < -0.99999f)
        {
            Vector3 any = Vector3.Cross(from, MathF.Abs(from.X) < 0.9f ? Vector3.UnitX : Vector3.UnitZ);
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(any), MathF.PI);
        }

        return Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), 1f + dot));
    }

    /// <summary>A turn whose X axis is <paramref name="forward"/> and whose Y axis leans to <paramref name="across"/>.</summary>
    public static Quaternion Frame(Vector3 forward, Vector3 across)
    {
        Vector3 x = Vector3.Normalize(forward);
        Vector3 z = Vector3.Normalize(Vector3.Cross(x, across));
        return FromAxes(x, Vector3.Cross(z, x), z);
    }

    /// <summary>The turn that takes the unit axes to these three.</summary>
    public static Quaternion FromAxes(Vector3 x, Vector3 y, Vector3 z) => Quaternion.Normalize(
        Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));

    /// <summary>How far <paramref name="turn"/> turns about the unit vector <paramref name="axis"/>, from -PI to PI.</summary>
    public static float Twist(Quaternion turn, Vector3 axis) =>
        MathF.IEEERemainder(2f * MathF.Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W), MathF.Tau);
}
