using System.Numerics;
using Dustline.Engine.Physics;

namespace Dustline.Engine.Navigation;

/// <summary>
/// Where people can walk, on a grid of half a meter, and the ways between places. Built once per level; queries
/// allocate nothing, but share working memory, so one grid serves one thread.
/// </summary>
public sealed class NavigationGrid
{
    /// <summary>Room that whoever follows a route needs around them, in meters.</summary>
    public const float AgentRadiusMeters = 0.35f;

    private const float AgentHeightMeters = 1.8f;
    private const float CellMeters = 0.5f;
    // Nothing within this distance of a cell's middle: no place in the cell needs a look at the boxes.
    private const float ClearMeters = 1f;
    private const float SteepestRise = 0.9f;
    private const float WalkCheckMeters = 0.25f;
    // As far as somebody needs to get away from what they lean on. Less than the thinnest wall and the room on both its sides.
    private const float WalksOutMeters = 0.6f;
    private const int StraightenCells = 40;
    private const int SearchRings = 24;
    private const int Unvisited = -1;

    private readonly CollisionWorld _world;
    private readonly int _half;
    private readonly int _side;
    private readonly bool[] _open;
    private readonly bool[] _steep;
    private readonly bool[] _nearSolid;
    private readonly int[] _cameFrom;
    private readonly int[] _queue;

    /// <summary>Works out where people fit in a level.</summary>
    /// <param name="world">Its ground and everything solid in it.</param>
    public NavigationGrid(CollisionWorld world)
    {
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _half = (int)(world.WorldHalfExtentMeters / CellMeters);
        _side = (2 * _half) + 1;
        int count = _side * _side;
        _open = new bool[count];
        _steep = new bool[count];
        _nearSolid = new bool[count];
        _cameFrom = new int[count];
        _queue = new int[count];

        for (int i = 0; i < count; i++)
        {
            Vector2 middle = Middle(i);
            float ground = world.GroundHeight(middle);
            _steep[i] = IsSteep(ground, middle + new Vector2(CellMeters, 0f)) || IsSteep(ground, middle + new Vector2(0f, CellMeters));
            _open[i] = !_steep[i] && !world.IsBlocked(middle, AgentRadiusMeters, AgentHeightMeters);
            _nearSolid[i] = world.IsBlocked(middle, ClearMeters, AgentHeightMeters);
        }

        // Mountains only block the very spot they cover, so a cell beside a closed one is never taken as clear.
        for (int i = 0; i < count; i++)
        {
            if (!_open[i])
            {
                (int x, int z) = (i % _side, i / _side);
                for (int side = Math.Max(0, z - 1); side <= Math.Min(_side - 1, z + 1); side++)
                {
                    _nearSolid.AsSpan((side * _side) + Math.Max(0, x - 1), Math.Min(_side - 1, x + 1) - Math.Max(0, x - 1) + 1).Fill(true);
                }
            }
        }
    }

    /// <summary>Whether nobody fits here.</summary>
    public bool IsBlocked(Vector2 place)
    {
        int cell = CellAt(place);
        return cell < 0 || _steep[cell] || (_nearSolid[cell] && _world.IsBlocked(place, AgentRadiusMeters, AgentHeightMeters));
    }

    /// <summary>The place itself, or the nearest one where somebody fits.</summary>
    public Vector2 FindFree(Vector2 place) =>
        !IsBlocked(place) ? place : Nearest(place) is int cell and >= 0 ? Middle(cell) : place;

    /// <summary>Whether somebody can walk straight from one place to the other.</summary>
    public bool HasClearWalk(Vector2 from, Vector2 to)
    {
        float distance = Vector2.Distance(from, to);
        int steps = Math.Max(1, (int)MathF.Ceiling(distance / WalkCheckMeters));
        // Whoever already stands too close to something may walk out of it.
        bool isInside = IsBlocked(from);
        for (int i = 1; i <= steps; i++)
        {
            bool isHit = IsBlocked(Vector2.Lerp(from, to, (float)i / steps));
            if (isHit && (!isInside || distance * i / steps > WalksOutMeters))
            {
                return false;
            }

            isInside &= isHit;
        }

        return !isInside;
    }

    /// <summary>Finds the corners to walk through, straightened where the way is clear.</summary>
    /// <param name="from">Where they are.</param>
    /// <param name="to">Where they want to go.</param>
    /// <param name="corners">Receives the corners, the goal last. Empty when there is no way.</param>
    public void FindRoute(Vector2 from, Vector2 to, List<Vector2> corners)
    {
        ArgumentNullException.ThrowIfNull(corners);
        corners.Clear();
        if (HasClearWalk(from, to))
        {
            corners.Add(to);
            return;
        }

        (int start, int end) = (Nearest(from), Nearest(to));
        if (start < 0 || end < 0 || !Spread(start, end))
        {
            return;
        }

        // The search ran backwards from the goal, so this walks forwards. Its memory is free again by now.
        int count = 0;
        for (int cell = start; ; cell = _cameFrom[cell])
        {
            _queue[count++] = cell;
            if (cell == end)
            {
                break;
            }
        }

        Vector2 at = from;
        for (int i = 0; i < count; i++)
        {
            int next = Math.Min(count, i + StraightenCells) - 1;
            while (next > i && !HasClearWalk(at, Middle(_queue[next])))
            {
                next--;
            }

            i = next;
            at = Middle(_queue[i]);
            corners.Add(at);
        }
    }

    private bool Spread(int start, int end)
    {
        Array.Fill(_cameFrom, Unvisited);
        _cameFrom[end] = end;
        _queue[0] = end;
        int filled = 1;
        for (int next = 0; next < filled; next++)
        {
            int cell = _queue[next];
            if (cell == start)
            {
                return true;
            }

            int x = cell % _side;
            Visit(x > 0, cell - 1);
            Visit(x + 1 < _side, cell + 1);
            Visit(cell >= _side, cell - _side);
            Visit(cell + _side < _open.Length, cell + _side);

            void Visit(bool isInside, int other)
            {
                if (isInside && _open[other] && _cameFrom[other] == Unvisited)
                {
                    _cameFrom[other] = cell;
                    _queue[filled++] = other;
                }
            }
        }

        return false;
    }

    private int Nearest(Vector2 place)
    {
        (int x, int z) = Column(place);
        for (int ring = 0; ring < SearchRings; ring++)
        {
            int best = -1;
            float nearest = float.MaxValue;
            for (int dz = -ring; dz <= ring; dz++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    int cell = Math.Max(Math.Abs(dx), Math.Abs(dz)) == ring ? Index(x + dx, z + dz) : -1;
                    if (cell >= 0 && _open[cell] && Vector2.DistanceSquared(Middle(cell), place) < nearest)
                    {
                        (best, nearest) = (cell, Vector2.DistanceSquared(Middle(cell), place));
                    }
                }
            }

            if (best >= 0)
            {
                return best;
            }
        }

        return -1;
    }

    private bool IsSteep(float ground, Vector2 beside) => MathF.Abs(_world.GroundHeight(beside) - ground) > SteepestRise * CellMeters;

    private Vector2 Middle(int cell) => new Vector2((cell % _side) - _half, (cell / _side) - _half) * CellMeters;

    private (int X, int Z) Column(Vector2 place) =>
        ((int)MathF.Round(place.X / CellMeters) + _half, (int)MathF.Round(place.Y / CellMeters) + _half);

    private int CellAt(Vector2 place)
    {
        (int x, int z) = Column(place);
        return Index(x, z);
    }

    private int Index(int x, int z) => x >= 0 && z >= 0 && x < _side && z < _side ? (z * _side) + x : -1;
}
