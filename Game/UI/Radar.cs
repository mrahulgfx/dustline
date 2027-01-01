using System.Numerics;
using Dustline.Engine.Mathematics;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Game.AI;
using Dustline.Game.World;

namespace Dustline.Game.UI;

/// <summary>The round view from above: walls, the guards the player has seen, and everybody of a wave. Ahead is up.</summary>
/// <remarks>Its reach follows <c>GameInRust/native/src/hud.rs</c>. Smaller and fainter since the owner asked for a calm screen.</remarks>
internal static class Radar
{
    public const float Radius = 48f;
    private const float ReachMeters = 30f;
    // What is lower than this can be stepped over or looked across, and what starts higher is a roof.
    private const float LowMeters = 0.6f;
    private const float HighMeters = 1.6f;
    private static readonly Vector4 Ground = new(0.027f, 0.094f, 0.125f, 0.45f);
    private static readonly Vector4 Wall = new(0.36f, 0.416f, 0.44f, 0.75f);
    /// <summary>Supply crates, here and on the map.</summary>
    internal static readonly Vector4 Supply = new(0.36f, 0.86f, 0.52f, 1f);
    private static readonly Vector4 Rim = new(1f, 1f, 1f, 0.25f);
    private static readonly Vector4 Seen = new(1f, 0.604f, 0.478f, 1f);
    private static readonly Vector4 Fighting = new(1f, 0.333f, 0.204f, 1f);

    public static void Draw(Canvas canvas, Vector2 middle, OutpostSession session)
    {
        canvas.Disc(middle, Radius, Ground);
        Vector2 player = session.Player.Position;
        float yaw = session.Player.YawRadians;
        Vector2 right = PlanarOrientation.GetRight(yaw);
        Vector2 ahead = PlanarOrientation.GetForward(yaw);
        const float unitsPerMeter = Radius / ReachMeters;
        Vector2 OnRadar(Vector2 place)
        {
            Vector2 to = place - player;
            return new Vector2(Vector2.Dot(to, right), -Vector2.Dot(to, ahead)) * unitsPerMeter;
        }

        float ground = session.CollisionWorld.GroundHeight(player);
        IReadOnlyList<AxisAlignedBox> boxes = session.CollisionWorld.Boxes;
        for (int i = 0; i < boxes.Count; i++)
        {
            AxisAlignedBox box = boxes[i];
            Vector2 min = new(box.Min.X, box.Min.Z);
            Vector2 max = new(box.Max.X, box.Max.Z);
            if (box.Max.Y < ground + LowMeters || box.Min.Y > ground + HighMeters
                || Vector2.Distance(Vector2.Clamp(player, min, max), player) > ReachMeters)
            {
                continue;
            }

            // Thin walls would vanish at this scale.
            Vector2 half = Vector2.Max((max - min) * (unitsPerMeter / 2f), new Vector2(0.6f));
            canvas.Turned(OverlayKind.Shape, middle + OnRadar((min + max) / 2f), half, -yaw, Wall, middle, Radius);
        }

        if (session.Squad is GuardSquad squad)
        {
            for (int i = 0; i < squad.Guards.Length; i++)
            {
                Guard guard = squad.Guards[i];
                if (!guard.Body.IsAlive || !(guard.Hunts || session.Sightings!.HasSeen(i)))
                {
                    continue;
                }

                // Beyond the edge they stay on it, so the direction is never lost.
                Vector2 at = OnRadar(guard.Body.Position);
                float most = Radius - 7f;
                at = at.Length() > most ? Vector2.Normalize(at) * most : at;
                canvas.Disc(middle + at, 3f, guard.Alert == GuardAlert.Fight ? Fighting : Seen);
            }
        }

        if (session.Crates is SupplyCrates crates)
        {
            // Supply crates that are still full, in green at the rim as well, so that nobody searches in vain.
            foreach (ref readonly Vector2 place in crates.Full)
            {
                Vector2 at = OnRadar(place);
                float most = Radius - 5f;
                at = at.Length() > most ? Vector2.Normalize(at) * most : at;
                canvas.Turned(OverlayKind.Shape, middle + at, new Vector2(2.6f), 0f, Supply);
            }
        }

        if (session.Raid?.Current is RaidPlan.Step step)
        {
            Vector2 at = OnRadar(step.Place);
            float most = Radius - 6f;
            at = at.Length() > most ? Vector2.Normalize(at) * most : at;
            canvas.Turned(OverlayKind.Shape, middle + at, new Vector2(3.4f), MathF.PI / 4f, Palette.Gold);
        }

        canvas.Disc(middle, Radius, Rim, border: 1f);
        canvas.Turned(OverlayKind.Triangle, middle, new Vector2(3.4f, 5f), 0f, Palette.Gold);
    }
}
