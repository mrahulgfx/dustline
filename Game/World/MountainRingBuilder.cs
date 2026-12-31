using System.Numerics;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Scene;

namespace Dustline.Game.World;

/// <summary>
/// Fits the authored ridge rings around the square compound. As authored they are circles that spill over
/// its corner walls, are open behind the crest, and leave no way out for the access road.
/// </summary>
public static class MountainRingBuilder
{
    // The inner ring's foot was modelled at this radius, and has to clear the walls at 30 m.
    private const float AuthoredFootRadiusMeters = 34f;
    private const float ClearHalfExtentMeters = 35f;
    // The texture runs three times from the foot of a ridge to its last row. That row used to be the crest;
    // now the slope rises out of the sand, peaks before it and comes down again behind.
    private const float TextureRepeatsUpSlope = 3f;
    private const float FootPosition = 0.1f;
    private const float CrestPosition = 0.74f;
    private const float CrestHeightGain = 1.25f;
    private const float FootDepthMeters = 1.5f;
    private const float PassInnerMeters = 4.5f;
    private const float PassOuterMeters = 13f;
    private const float TileRepeatMeters = 6f;

    /// <summary>Returns a copy of a ridge moved clear of the walls and closed behind, with a pass cut along <paramref name="passRoad"/>.</summary>
    public static ModelPrimitivePart Fit(ModelPrimitivePart ridge, LevelEnvironment.Road? passRoad)
    {
        var positions = new Vector3[ridge.VertexCount];
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i] = FitVertex(ridge.Vertices[i], passRoad);
        }

        Vector3[] normals = SmoothNormals(positions, ridge.Indices);
        var vertices = new TexturedVertex[positions.Length];
        Vector3 min = new(float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity);
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 position = positions[i];
            min = Vector3.Min(min, position);
            max = Vector3.Max(max, position);
            // The same planar mapping as the terrain, so sand runs from one into the other without a seam.
            Vector3 tangent = Vector3.Normalize(Vector3.Cross(normals[i], Vector3.UnitZ));
            vertices[i] = new TexturedVertex(position, normals[i], new Vector4(tangent, -1f),
                new Vector2(position.X, position.Z) / TileRepeatMeters, Vector4.One);
        }

        return new ModelPrimitivePart(ridge.Name, vertices, ridge.Indices.ToArray(), ridge.Material, new AxisAlignedBox(min, max));
    }

    private static Vector3 FitVertex(in TexturedVertex vertex, LevelEnvironment.Road? passRoad)
    {
        Vector3 position = vertex.Position;
        var flat = new Vector2(position.X, position.Z);
        Vector2 outward = Vector2.Normalize(flat);
        float footRadius = ClearHalfExtentMeters / MathF.Max(MathF.Abs(outward.X), MathF.Abs(outward.Y));
        flat += outward * (footRadius - AuthoredFootRadiusMeters);

        // glTF counts V downward, so the slope runs from V = 1 at the foot to V = -2 at the last row.
        float alongSlope = (1f - vertex.TexCoord.Y) / TextureRepeatsUpSlope;
        float buried = EnvironmentMeshBuilder.SampleOutpostDesertHeight(flat.X, flat.Y) - FootDepthMeters;
        float height = position.Y * (position.Y > 0f ? CrestHeightGain : 1f);
        float exposed = EnvironmentMeshBuilder.SmoothStep(alongSlope, 0f, FootPosition)
            * (1f - EnvironmentMeshBuilder.SmoothStep(alongSlope, CrestPosition, 1f));
        height = float.Lerp(MathF.Min(height, buried), height, exposed);
        if (passRoad is not null)
        {
            float shoulder = EnvironmentMeshBuilder.SmoothStep(
                LevelEnvironment.DistanceToCentre(passRoad, flat), PassInnerMeters, PassOuterMeters);
            height = float.Lerp(MathF.Min(height, buried), height, shoulder);
        }

        return new Vector3(flat.X, height, flat.Y);
    }

    private static Vector3[] SmoothNormals(Vector3[] positions, ReadOnlySpan<uint> indices)
    {
        // Texture seams duplicate vertices, so gather by position to keep the slope smooth across them.
        var sums = new Dictionary<Vector3, Vector3>(positions.Length);
        for (int i = 0; i < indices.Length; i += 3)
        {
            Vector3 a = positions[(int)indices[i]];
            Vector3 b = positions[(int)indices[i + 1]];
            Vector3 c = positions[(int)indices[i + 2]];
            Vector3 areaNormal = Vector3.Cross(b - a, c - a);
            foreach (Vector3 corner in (ReadOnlySpan<Vector3>)[a, b, c])
            {
                sums[corner] = sums.GetValueOrDefault(corner) + areaNormal;
            }
        }

        return Array.ConvertAll(positions, position => Vector3.Normalize(sums[position]));
    }
}
