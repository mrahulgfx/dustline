using System.Numerics;
using Dustline.Engine.Physics;

namespace Dustline.Game.AI;

/// <summary>Finds places beside the solid boxes of a level that hide a kneeling soldier and that they can shoot from.</summary>
internal static class CoverFinder
{
    private const float KneelingEyeMeters = 0.8f;
    private const float StandingEyeMeters = 1.55f;
    private const float FromWallMeters = 0.7f;
    private const float NearestToPlayerMeters = 6f;

    // Steps to the side out of cover, the shortest first. The first shoots over it.
    private static readonly float[] PeekSteps = [0f, 0.9f, -0.9f, 1.6f, -1.6f, 2.3f, -2.3f];

    /// <summary>A place to kneel at, and where to step out to for a shot.</summary>
    internal readonly record struct Cover(Vector2 Place, Vector2 Peek);

    /// <param name="squad">The level, the player and the places others have taken.</param>
    /// <param name="from">Where the guard is now.</param>
    /// <param name="flank">The side to come round at the player: -1 or 1, or 0 for none.</param>
    /// <param name="isForward">Asks for a place nearer to the player that can be shot from.</param>
    internal static Cover? Find(GuardSquad squad, Vector2 from, float flank, bool isForward)
    {
        Vector2 player = squad.PlayerPlace;
        float now = Vector2.Distance(from, player);
        float best = isForward ? 15f : 12f;
        Vector2 across = Perpendicular(Normalize(from - player));
        Cover? found = null;
        IReadOnlyList<AxisAlignedBox> boxes = squad.World.Boxes;
        for (int i = 0; i < boxes.Count; i++)
        {
            AxisAlignedBox box = boxes[i];
            Vector3 middle = (box.Min + box.Max) / 2f;
            for (int side = 0; side < 4; side++)
            {
                Vector2 place = side switch
                {
                    0 => new Vector2(box.Max.X + FromWallMeters, middle.Z),
                    1 => new Vector2(box.Min.X - FromWallMeters, middle.Z),
                    2 => new Vector2(middle.X, box.Max.Z + FromWallMeters),
                    _ => new Vector2(middle.X, box.Min.Z - FromWallMeters)
                };
                float way = Vector2.Distance(place, from);
                float left = Vector2.Distance(place, player);
                // Those who come round a side take the places out there first.
                float price = way - (isForward ? flank * Vector2.Dot(Normalize(place - player), across) * 5f : 0f);
                if (price >= best || left < NearestToPlayerMeters || (isForward && (way < 2f || left > now - 1.5f))
                    || squad.IsTaken(place) || squad.Grid.IsBlocked(place) || !Hides(squad, place))
                {
                    continue;
                }

                Vector2? peek = FindPeek(squad, place);
                if (peek is null && isForward)
                {
                    continue;
                }

                best = price;
                found = new Cover(place, peek ?? place);
            }
        }

        return found;
    }

    /// <summary>Whether something stands between the player's eyes and someone kneeling here.</summary>
    internal static bool Hides(GuardSquad squad, Vector2 place)
    {
        Vector3 low = Above(squad, place, KneelingEyeMeters);
        Vector3 to = squad.PlayerEye - low;
        float distance = to.Length();
        return squad.World.RayDistance(low, to / distance, distance) < distance - 0.4f;
    }

    private static Vector2? FindPeek(GuardSquad squad, Vector2 place)
    {
        Vector2 across = Perpendicular(Normalize(squad.PlayerPlace - place));
        foreach (float step in PeekSteps)
        {
            Vector2 spot = place + (across * step);
            if (!squad.Grid.IsBlocked(spot) && squad.World.IsLineClear(Above(squad, spot, StandingEyeMeters), squad.PlayerEye)
                && squad.Grid.HasClearWalk(place, spot))
            {
                return spot;
            }
        }

        return null;
    }

    private static Vector3 Above(GuardSquad squad, Vector2 place, float height) =>
        new(place.X, squad.World.GroundHeight(place) + height, place.Y);

    private static Vector2 Perpendicular(Vector2 way) => new(-way.Y, way.X);

    private static Vector2 Normalize(Vector2 way) => way.LengthSquared() > 1e-8f ? Vector2.Normalize(way) : Vector2.UnitX;
}
