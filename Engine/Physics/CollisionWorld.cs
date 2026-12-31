using System.Numerics;

namespace Dustline.Engine.Physics;

/// <summary>
/// Static horizontal collision environment composed of axis-aligned boxes and a playable square boundary.
/// </summary>
public sealed class CollisionWorld
{
    /// <summary>Default half-extent of the playable horizontal square in meters.</summary>
    public const float DefaultWorldHalfExtentMeters = 120f;

    // The ground is divided into squares that know the boxes near them, so that a query meets a few and not all.
    private const float SquareMeters = 2f;
    private const float WidestAgentMeters = 1f;

    private readonly AxisAlignedBox[] _boxes;
    private readonly AxisAlignedBox[][] _squares;
    private readonly int _squaresPerSide;
    private readonly TerrainSurface? _terrain;
    private readonly TerrainSurface? _mountains;

    /// <summary>World-space ground elevation at an agent's X/Z coordinates. Zero where no terrain is mapped.</summary>
    public float GroundHeight(Vector2 position)
    {
        float height = _terrain?.HeightAt(position) ?? 0f;
        return float.IsNegativeInfinity(height) ? 0f : height;
    }

    // Limit climbing and descending to a 1:1 grade so a single step cannot scale a cliff.
    private bool IsGentleSlope(Vector2 from, Vector2 to) =>
        _terrain is null || MathF.Abs(GroundHeight(to) - GroundHeight(from)) <= Vector2.Distance(from, to) + 0.00001f;

    /// <summary>
    /// Creates a collision world from a set of static boxes.
    /// </summary>
    /// <param name="boxes">Static collision boxes in world meters.</param>
    /// <param name="worldHalfExtentMeters">Maximum absolute X or Z coordinate allowed for agents in meters.</param>
    /// <param name="terrain">Optional walkable ground shared by movement and camera height queries.</param>
    /// <param name="mountains">Optional rock faces. They block wherever they stand above the ground.</param>
    public CollisionWorld(
        IEnumerable<AxisAlignedBox> boxes,
        float worldHalfExtentMeters = DefaultWorldHalfExtentMeters,
        TerrainSurface? terrain = null,
        TerrainSurface? mountains = null)
    {
        ArgumentNullException.ThrowIfNull(boxes);

        if (!float.IsFinite(worldHalfExtentMeters) || worldHalfExtentMeters <= 0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(worldHalfExtentMeters),
                worldHalfExtentMeters,
                "World half-extent must be positive and finite.");
        }

        _boxes = boxes is AxisAlignedBox[] array ? [.. array] : [.. boxes];
        WorldHalfExtentMeters = worldHalfExtentMeters;
        _terrain = terrain;
        _mountains = mountains;

        _squaresPerSide = (int)MathF.Ceiling(2f * worldHalfExtentMeters / SquareMeters) + 1;
        var near = new List<AxisAlignedBox>[_squaresPerSide * _squaresPerSide];
        foreach (AxisAlignedBox box in _boxes)
        {
            for (int z = Square(box.Min.Z - WidestAgentMeters); z <= Square(box.Max.Z + WidestAgentMeters); z++)
            {
                for (int x = Square(box.Min.X - WidestAgentMeters); x <= Square(box.Max.X + WidestAgentMeters); x++)
                {
                    (near[(z * _squaresPerSide) + x] ??= []).Add(box);
                }
            }
        }

        _squares = Array.ConvertAll(near, static boxes => boxes?.ToArray() ?? []);
    }

    private int Square(float coordinate) =>
        Math.Clamp((int)((coordinate + WorldHalfExtentMeters) / SquareMeters), 0, _squaresPerSide - 1);

    /// <summary>Read-only list of static collision boxes in world meters.</summary>
    public IReadOnlyList<AxisAlignedBox> Boxes => _boxes;

    /// <summary>Half-extent of the square world boundary on both X and Z axes in meters.</summary>
    public float WorldHalfExtentMeters { get; }

    /// <summary>
    /// Checks whether a character column at <paramref name="horizontalPosition"/> is outside the world
    /// bounds, inside a mountain, or intersects any static collision box.
    /// </summary>
    public bool IsBlocked(Vector2 horizontalPosition, float agentRadiusMeters, float agentHeightMeters)
    {
        // Planar Vector2 stores horizontal ground coordinates as (X, Z).
        float worldX = horizontalPosition.X;
        float worldZ = horizontalPosition.Y;

        if (MathF.Abs(worldX) > WorldHalfExtentMeters || MathF.Abs(worldZ) > WorldHalfExtentMeters)
        {
            return true;
        }

        float ground = GroundHeight(horizontalPosition);
        if (_mountains?.HeightAt(horizontalPosition) > ground)
        {
            return true;
        }

        AxisAlignedBox[] boxes = agentRadiusMeters <= WidestAgentMeters
            ? _squares[(Square(worldZ) * _squaresPerSide) + Square(worldX)]
            : _boxes;
        for (int index = 0; index < boxes.Length; index++)
        {
            if (boxes[index].IntersectsVerticalColumn(horizontalPosition, agentRadiusMeters, agentHeightMeters, ground))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Distance along a ray to the first box, or <paramref name="limit"/>.</summary>
    public float RayDistance(Vector3 origin, Vector3 direction, float limit)
    {
        Vector3 inverse = Vector3.One / direction;
        for (int index = 0; index < _boxes.Length; index++)
        {
            Vector3 a = (_boxes[index].Min - origin) * inverse;
            Vector3 b = (_boxes[index].Max - origin) * inverse;
            Vector3 near = Vector3.Min(a, b);
            Vector3 far = Vector3.Max(a, b);
            float enter = MathF.Max(0f, MathF.Max(near.X, MathF.Max(near.Y, near.Z)));
            if (enter < limit && MathF.Min(far.X, MathF.Min(far.Y, far.Z)) >= enter)
            {
                limit = enter;
            }
        }

        return limit;
    }

    /// <summary>Whether no box stands between two points.</summary>
    public bool IsLineClear(Vector3 from, Vector3 to)
    {
        float distance = Vector3.Distance(from, to);
        return distance < 0.001f || RayDistance(from, (to - from) / distance, distance) >= distance;
    }

    /// <summary>
    /// Applies a planar displacement using axis-separated X then Z checks so agents slide smoothly along walls.
    /// </summary>
    /// <param name="currentPosition">Starting horizontal position (X, Z) in meters.</param>
    /// <param name="displacement">Desired horizontal displacement (dX, dZ) in meters.</param>
    /// <param name="agentRadiusMeters">Character collision radius in meters.</param>
    /// <param name="agentHeightMeters">Character standing height in meters.</param>
    /// <returns>The collision-resolved horizontal position in meters.</returns>
    public Vector2 ResolveHorizontalMovement(
        Vector2 currentPosition,
        Vector2 displacement,
        float agentRadiusMeters,
        float agentHeightMeters)
    {
        Vector2 resolvedPosition = currentPosition;

        // Resolve X and Z independently so pressing diagonally into a wall preserves parallel sliding.
        if (displacement.X != 0f)
        {
            Vector2 candidateX = new(resolvedPosition.X + displacement.X, resolvedPosition.Y);
            if (IsGentleSlope(resolvedPosition, candidateX) && !IsBlocked(candidateX, agentRadiusMeters, agentHeightMeters))
            {
                resolvedPosition = candidateX;
            }
        }

        if (displacement.Y != 0f)
        {
            Vector2 candidateZ = new(resolvedPosition.X, resolvedPosition.Y + displacement.Y);
            if (IsGentleSlope(resolvedPosition, candidateZ) && !IsBlocked(candidateZ, agentRadiusMeters, agentHeightMeters))
            {
                resolvedPosition = candidateZ;
            }
        }

        return resolvedPosition;
    }
}
