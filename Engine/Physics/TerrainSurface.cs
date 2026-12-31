using System.Numerics;
using Dustline.Engine.Resources.Models;

namespace Dustline.Engine.Physics;

/// <summary>Indexes triangles in world metres and answers how high their topmost surface stands at X/Z.</summary>
public sealed class TerrainSurface
{
    private const float CellSize = 2f;
    private readonly Dictionary<(int X, int Z), List<Triangle>> _cells = [];

    private readonly record struct Triangle(Vector3 Origin, Vector3 U, Vector3 V, float InverseArea);
    private static int Cell(float coordinate) => (int)MathF.Floor(coordinate / CellSize);

    /// <summary>Builds the lookup once from world-space geometry.</summary>
    public TerrainSurface(IEnumerable<ModelPrimitivePart> parts)
    {
        foreach (var part in parts)
        {
            var vertices = part.Vertices;
            var indices = part.Indices;
            for (int i = 0; i < indices.Length; i += 3)
            {
                Vector3 a = vertices[(int)indices[i]].Position;
                Vector3 b = vertices[(int)indices[i + 1]].Position;
                Vector3 c = vertices[(int)indices[i + 2]].Position;
                Vector3 u = b - a;
                Vector3 v = c - a;
                float area = u.X * v.Z - u.Z * v.X;
                if (MathF.Abs(area) < 1e-7f)
                {
                    continue;
                }
                var triangle = new Triangle(a, u, v, 1f / area);
                Vector3 min = Vector3.Min(a, Vector3.Min(b, c));
                Vector3 max = Vector3.Max(a, Vector3.Max(b, c));
                for (int z = Cell(min.Z); z <= Cell(max.Z); z++)
                {
                    for (int x = Cell(min.X); x <= Cell(max.X); x++)
                    {
                        if (!_cells.TryGetValue((x, z), out var bucket))
                        {
                            _cells[(x, z)] = bucket = [];
                        }
                        bucket.Add(triangle);
                    }
                }
            }
        }
    }

    /// <summary>Interpolates the rendered triangles at X/Z. Negative infinity where nothing is mapped.</summary>
    public float HeightAt(Vector2 position)
    {
        float highest = float.NegativeInfinity;
        if (_cells.TryGetValue((Cell(position.X), Cell(position.Y)), out var bucket))
        {
            foreach (var triangle in bucket)
            {
                float dx = position.X - triangle.Origin.X;
                float dz = position.Y - triangle.Origin.Z;
                float u = (dx * triangle.V.Z - dz * triangle.V.X) * triangle.InverseArea;
                float v = (dz * triangle.U.X - dx * triangle.U.Z) * triangle.InverseArea;
                if (u >= -1e-5f && v >= -1e-5f && u + v <= 1.00001f)
                {
                    highest = MathF.Max(highest, triangle.Origin.Y + u * triangle.U.Y + v * triangle.V.Y);
                }
            }
        }
        return highest;
    }
}
