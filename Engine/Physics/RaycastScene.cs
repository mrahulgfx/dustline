using System.Numerics;
using Dustline.Engine.Resources.Models;

namespace Dustline.Engine.Physics;

/// <summary>What a ray met.</summary>
/// <param name="Distance">Distance from the origin in meters.</param>
/// <param name="Normal">Unit normal on the side the ray came from.</param>
/// <param name="Surface">The number given when the triangle was added.</param>
public readonly record struct RayHit(float Distance, Vector3 Normal, int Surface);

/// <summary>
/// Finds the first visible triangle along a ray. Triangles are sorted into square columns on the ground, and a ray
/// only looks into the columns it passes.
/// </summary>
public sealed class RaycastScene
{
    private const float CellSize = 2f;
    private readonly Dictionary<(int X, int Z), List<Triangle>> _cells = [];

    private readonly record struct Triangle(Vector3 Origin, Vector3 U, Vector3 V, int Surface);

    /// <summary>Number of triangles added.</summary>
    public int TriangleCount { get; private set; }

    /// <summary>Adds a mesh placed in the world.</summary>
    /// <param name="part">The mesh.</param>
    /// <param name="world">Its world transform.</param>
    /// <param name="surface">Any number that says what it is made of.</param>
    public void Add(ModelPrimitivePart part, in Matrix4x4 world, int surface)
    {
        ReadOnlySpan<uint> indices = part.Indices;
        for (int i = 0; i < indices.Length; i += 3)
        {
            Vector3 a = Vector3.Transform(part.Vertices[(int)indices[i]].Position, world);
            Vector3 b = Vector3.Transform(part.Vertices[(int)indices[i + 1]].Position, world);
            Vector3 c = Vector3.Transform(part.Vertices[(int)indices[i + 2]].Position, world);
            var triangle = new Triangle(a, b - a, c - a, surface);
            Vector3 min = Vector3.Min(a, Vector3.Min(b, c));
            Vector3 max = Vector3.Max(a, Vector3.Max(b, c));
            for (int z = Cell(min.Z); z <= Cell(max.Z); z++)
            {
                for (int x = Cell(min.X); x <= Cell(max.X); x++)
                {
                    if (!_cells.TryGetValue((x, z), out List<Triangle>? column))
                    {
                        _cells[(x, z)] = column = [];
                    }

                    column.Add(triangle);
                }
            }

            TriangleCount++;
        }
    }

    /// <summary>Finds the first triangle within <paramref name="maxDistance"/>, seen from either side.</summary>
    /// <param name="origin">Where the ray starts.</param>
    /// <param name="direction">Unit direction.</param>
    /// <param name="maxDistance">Length of the ray in meters.</param>
    /// <param name="hit">What it met.</param>
    public bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out RayHit hit)
    {
        hit = new RayHit(maxDistance, Vector3.Zero, 0);
        bool found = false;
        int x = Cell(origin.X);
        int z = Cell(origin.Z);
        (int stepX, float nextX, float everyX) = Walk(origin.X, direction.X, x);
        (int stepZ, float nextZ, float everyZ) = Walk(origin.Z, direction.Z, z);
        while (true)
        {
            if (_cells.TryGetValue((x, z), out List<Triangle>? column))
            {
                foreach (Triangle triangle in column)
                {
                    if (Intersect(triangle, origin, direction) is float distance && distance < hit.Distance)
                    {
                        Vector3 normal = Vector3.Normalize(Vector3.Cross(triangle.U, triangle.V));
                        hit = new RayHit(distance, Vector3.Dot(normal, direction) > 0f ? -normal : normal, triangle.Surface);
                        found = true;
                    }
                }
            }

            // A hit beyond this column may still have a nearer one in the next.
            float leaves = MathF.Min(nextX, nextZ);
            if (hit.Distance <= leaves)
            {
                return found;
            }

            if (nextX < nextZ)
            {
                x += stepX;
                nextX += everyX;
            }
            else
            {
                z += stepZ;
                nextZ += everyZ;
            }
        }
    }

    private static int Cell(float coordinate) => (int)MathF.Floor(coordinate / CellSize);

    /// <summary>Which way a ray crosses the columns, how far it is to the first border and from each to the next.</summary>
    private static (int Step, float First, float Every) Walk(float origin, float direction, int cell)
    {
        if (MathF.Abs(direction) < 1e-7f)
        {
            return (0, float.PositiveInfinity, float.PositiveInfinity);
        }

        float border = (direction > 0f ? cell + 1 : cell) * CellSize;
        return (MathF.Sign(direction), (border - origin) / direction, CellSize / MathF.Abs(direction));
    }

    private static float? Intersect(in Triangle triangle, Vector3 origin, Vector3 direction)
    {
        Vector3 p = Vector3.Cross(direction, triangle.V);
        float determinant = Vector3.Dot(triangle.U, p);
        if (MathF.Abs(determinant) < 1e-10f)
        {
            return null;
        }

        Vector3 to = origin - triangle.Origin;
        float u = Vector3.Dot(to, p) / determinant;
        Vector3 q = Vector3.Cross(to, triangle.U);
        float v = Vector3.Dot(direction, q) / determinant;
        float distance = Vector3.Dot(triangle.V, q) / determinant;
        return u >= 0f && v >= 0f && u + v <= 1f && distance > 1e-4f ? distance : null;
    }
}
