using System.Numerics;
using Dustline.Engine.Navigation;

namespace Dustline.Game.AI;

/// <summary>Remembers the way somebody is on, and looks for a new one from time to time or when the goal moves.</summary>
public sealed class RouteFollower
{
    private const float ArrivalMeters = 0.25f;

    private readonly List<Vector2> _corners = new(256);
    private int _next;
    private float _untilSearch;
    private bool _isLost;

    /// <summary>The corner to walk to now, or null at the goal or without a way there.</summary>
    /// <param name="grid">Where they can walk.</param>
    /// <param name="from">Where they are.</param>
    /// <param name="goal">Where they want to go.</param>
    /// <param name="deltaSeconds">Time since the last call.</param>
    public Vector2? Next(NavigationGrid grid, Vector2 from, Vector2 goal, float deltaSeconds)
    {
        float distance = Vector2.Distance(from, goal);
        if (distance < ArrivalMeters)
        {
            return null;
        }

        _untilSearch -= deltaSeconds;
        // Close by, a new goal counts at once.
        bool isElsewhere = distance < 3f && _corners.Count > 0 && Vector2.Distance(_corners[^1], goal) > 0.4f;
        if (_untilSearch <= 0f || (!_isLost && (isElsewhere || _next >= _corners.Count)))
        {
            grid.FindRoute(from, goal, _corners);
            _next = 0;
            _isLost = _corners.Count == 0;
            // The way to a far goal hardly changes from one moment to the next.
            _untilSearch = Math.Clamp(distance * 0.04f, 0.45f, 2f);
        }

        while (_next < _corners.Count && Vector2.Distance(_corners[_next], from) < ArrivalMeters)
        {
            _next++;
        }

        return _next < _corners.Count ? _corners[_next] : null;
    }

    /// <summary>Whether the next corner is the last one.</summary>
    public bool IsOnLastStretch => _next >= _corners.Count - 1;

    /// <summary>Forgets the way.</summary>
    public void Reset()
    {
        _corners.Clear();
        _next = 0;
        _untilSearch = 0f;
        _isLost = false;
    }
}
