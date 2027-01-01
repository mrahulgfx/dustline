using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Game.AI;
using Dustline.Game.World;

namespace Dustline.Game.UI;

/// <summary>
/// The field computer: the place from straight above as it is this moment, with the goals, whoever has been seen, and the
/// player in the middle. The game goes on behind it.
/// </summary>
internal static class FieldMap
{
    public const float WidestMeters = 150f;
    public const float NarrowestMeters = 40f;
    private const float GridMeters = 20f;
    private static readonly Vector4 Glass = new(0.02f, 0.16f, 0.17f, 0.42f);
    private static readonly Vector4 Line = new(0.62f, 0.95f, 0.88f, 0.13f);
    private static readonly Vector4 Case = new(0.035f, 0.045f, 0.05f, 1f);
    private static readonly Vector4 Dark = new(0f, 0f, 0f, 0.6f);
    private static readonly Vector4 Seen = new(1f, 0.604f, 0.478f, 1f);
    private static readonly Vector4 Fighting = new(1f, 0.333f, 0.204f, 1f);
    private static readonly Vector4 Watching = new(0.45f, 1f, 0.62f, 0.9f);

    public static void Draw(Canvas canvas, OutpostSession session, float widthMeters)
    {
        float unit = canvas.Width / widthMeters;
        Vector2 middle = new Vector2(canvas.Width, canvas.Height) / 2f;
        Vector2 player = session.Player.Position;
        Vector2 OnMap(Vector2 place) => middle + ((place - player) * unit);

        canvas.Box(0f, 0f, canvas.Width, canvas.Height, Glass);
        for (float x = MathF.Ceiling((player.X - (widthMeters / 2f)) / GridMeters) * GridMeters; OnMap(new Vector2(x, 0f)).X < canvas.Width; x += GridMeters)
        {
            canvas.Box(OnMap(new Vector2(x, 0f)).X, 0f, 1f, canvas.Height, Line);
        }

        float tall = canvas.Height / unit;
        for (float z = MathF.Ceiling((player.Y - (tall / 2f)) / GridMeters) * GridMeters; OnMap(new Vector2(0f, z)).Y < canvas.Height; z += GridMeters)
        {
            canvas.Box(0f, OnMap(new Vector2(0f, z)).Y, canvas.Width, 1f, Line);
        }

        foreach ((Vector3 place, float yaw, bool works) in session.Cameras?.All ?? [])
        {
            Vector2 at = OnMap(new Vector2(place.X, place.Z));
            canvas.Turned(OverlayKind.Triangle, at + (new Vector2(MathF.Sin(yaw), MathF.Cos(yaw)) * 6f), new Vector2(6f, 6f), MathF.PI - yaw, works ? Watching : Palette.Dim);
        }

        if (session.Crates is SupplyCrates crates)
        {
            foreach (ref readonly Vector2 place in crates.Full)
            {
                canvas.Turned(OverlayKind.Shape, OnMap(place), new Vector2(7f), 0f, Dark);
                canvas.Turned(OverlayKind.Shape, OnMap(place), new Vector2(5f), 0f, Radar.Supply);
            }
        }

        for (int i = 0; i < session.Squad!.Guards.Length; i++)
        {
            Guard guard = session.Squad.Guards[i];
            if (guard.Body.IsAlive && (guard.Hunts || session.Sightings!.HasSeen(i)))
            {
                canvas.Disc(OnMap(guard.Body.Position), 4.5f, guard.Alert == GuardAlert.Fight ? Fighting : Seen);
            }
        }

        // The player: a diamond with a tail that points where they look.
        Vector2 ahead = session.Player.Forward;
        canvas.Turned(OverlayKind.Shape, middle + (ahead * 15f), new Vector2(1.1f, 9f), MathF.Atan2(ahead.X, -ahead.Y), Palette.White);
        canvas.Turned(OverlayKind.Shape, middle, new Vector2(7f), MathF.PI / 4f, Dark);
        canvas.Turned(OverlayKind.Shape, middle, new Vector2(4.6f), MathF.PI / 4f, Palette.White);

        const float edge = 34f;
        if (session.Raid is RaidMode raid)
        {
            DrawGoals(canvas, session, raid, OnMap, edge);
        }

        // The case of the computer, and how long a stretch of ground is.
        canvas.Box(0f, 0f, canvas.Width, canvas.Height, Case, 26f, edge * 0.55f);
        float long_ = GridMeters * unit;
        canvas.Box(canvas.Width - edge - 24f - long_, canvas.Height - edge - 16f, long_, 2f, Palette.White);
        canvas.Text(canvas.Width - edge - 24f, canvas.Height - edge - 38f, TextStyle.Label, "20 M", Palette.White, TextAlign.Right, hasShadow: true);
    }

    private static void DrawGoals(Canvas canvas, OutpostSession session, RaidMode raid, Func<Vector2, Vector2> onMap, float edge)
    {
        RaidPlan.Step[] steps = session.RaidPlan.Steps;
        Span<char> number = stackalloc char[4];
        float row = canvas.LineHeight(TextStyle.Small) + 7f;
        float top = canvas.Height - edge - 20f - (steps.Length * row);
        for (int i = 0; i < steps.Length; i++)
        {
            bool isDue = i == raid.StepNumber;
            Vector4 color = isDue ? Palette.Gold : i < raid.StepNumber ? Palette.Dim : Palette.Pale;
            number.TryWrite($"{i + 1}", out int length);
            canvas.Text(edge + 22f, top + (i * row), TextStyle.Small, number[..length], color, hasShadow: true);
            canvas.Text(edge + 46f, top + (i * row), TextStyle.Small, steps[i].Text, color, hasShadow: true);
            if (i < raid.StepNumber)
            {
                canvas.Box(edge + 44f, top + (i * row) + (canvas.LineHeight(TextStyle.Small) / 2f), canvas.Measure(TextStyle.Small, steps[i].Text) + 4f, 1.5f, Palette.Dim);
                continue;
            }

            // Goals out of the picture wait at its edge.
            Vector2 at = Vector2.Clamp(onMap(steps[i].Place), new Vector2(edge + 14f), new Vector2(canvas.Width - edge - 14f, canvas.Height - edge - 14f));
            float size = isDue ? 11f : 8.5f;
            canvas.Turned(OverlayKind.Shape, at, new Vector2(size + 1.5f), MathF.PI / 4f, Dark);
            canvas.Turned(OverlayKind.Shape, at, new Vector2(size), MathF.PI / 4f, isDue ? Palette.Gold : Palette.Pale.Faded(0.55f));
            canvas.TextIn(at.X, at.Y - 10f, 20f, TextStyle.Label, number[..length], Palette.Ink, TextAlign.Middle, 0f);
        }
    }
}
