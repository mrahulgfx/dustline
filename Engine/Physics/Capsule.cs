using System.Numerics;

namespace Dustline.Engine.Physics;

/// <summary>A rounded rod, for the limbs and bodies that bullets can meet.</summary>
/// <param name="Start">Middle of one round end.</param>
/// <param name="End">Middle of the other.</param>
/// <param name="Radius">Radius in meters.</param>
public readonly record struct Capsule(Vector3 Start, Vector3 End, float Radius)
{
    /// <summary>Distance along a ray with a unit direction to the surface, or null if it passes by or starts inside.</summary>
    public float? Raycast(Vector3 origin, Vector3 direction)
    {
        Vector3 axis = End - Start;
        Vector3 to = origin - Start;
        float axisAxis = Vector3.Dot(axis, axis);
        float axisRay = Vector3.Dot(axis, direction);
        float axisTo = Vector3.Dot(axis, to);
        float a = axisAxis - (axisRay * axisRay);
        float b = (axisAxis * Vector3.Dot(to, direction)) - (axisTo * axisRay);
        float c = (axisAxis * Vector3.Dot(to, to)) - (axisTo * axisTo) - (Radius * Radius * axisAxis);
        float inside = (b * b) - (a * c);
        if (inside < 0f)
        {
            return null;
        }

        float distance = (-b - MathF.Sqrt(inside)) / MathF.Max(a, 1e-9f);
        float along = axisTo + (distance * axisRay);
        if (along > 0f && along < axisAxis)
        {
            return distance > 0f ? distance : null;
        }

        // It misses the rod between the ends, but may meet one of them.
        Vector3 end = along <= 0f ? to : origin - End;
        float half = Vector3.Dot(direction, end);
        float rest = (half * half) - (Vector3.Dot(end, end) - (Radius * Radius));
        float round = -half - MathF.Sqrt(MathF.Max(0f, rest));
        return rest > 0f && round > 0f ? round : null;
    }
}
