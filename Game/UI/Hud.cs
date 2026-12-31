using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Game.AI;
using Dustline.Game.Characters.Player;
using Dustline.Game.Combat;
using Dustline.Game.Weapons;
using Dustline.Game.World;

namespace Dustline.Game.UI;

/// <summary>What the player sees over the picture while playing.</summary>
/// <remarks>Places, sizes, colours and words follow <c>GameInRust/native/src/hud.rs</c>.</remarks>
internal static class Hud
{
    private const float BarWidth = 180f;
    private const float FootPart = 0.06f;
    private const float SidePart = 0.04f;
    private const int MostTicks = 30;
    private const int MostNotices = 4;
    private const float NoticeWidth = 260f;
    private static readonly Vector4 PanelColor = new(0.043f, 0.071f, 0.094f, 0.847f);
    private static readonly Vector4 NoteColor = new(0.027f, 0.067f, 0.094f, 0.65f);
    private static readonly Vector4 Track = new(1f, 1f, 1f, 0.27f);
    private static readonly Vector4 HeadMark = new(1f, 0.745f, 0.208f, 1f);
    private static readonly Vector4 KillMark = new(1f, 0.333f, 0.2f, 1f);
    private static readonly Vector4 SightRed = new(1f, 0.204f, 0.125f, 1f);

    public static void Draw(Canvas canvas, OutpostSession session)
    {
        if (session.Combat is not PlayerCombat combat || !session.Health.IsAlive)
        {
            return;
        }

        if (combat.Weapon.IsScoped)
        {
            DrawScope(canvas);
        }

        Radar.Draw(canvas, new Vector2(canvas.Width * 0.03f, canvas.Height * 0.04f) + new Vector2(Radar.Radius), session);
        DrawState(canvas, session, combat);
        DrawHealth(canvas, session.Health);
        DrawGun(canvas, combat.Weapon);
        DrawNotices(canvas, session);
        DrawCrosshair(canvas, session.Player, combat);
        DrawNote(canvas, session.Waves, combat.Weapon);
        if (session.Waves is WaveMode waves)
        {
            DrawBanner(canvas, waves);
        }
    }

    /// <summary>What is seen through a telescope: a round picture with fine lines across.</summary>
    private static void DrawScope(Canvas canvas)
    {
        canvas.Scope(canvas.Height * 0.43f);
        Vector2 middle = new Vector2(canvas.Width, canvas.Height) / 2f;
        canvas.Turned(OverlayKind.Shape, middle, new Vector2(canvas.Height * 0.16f, 0.5f), 0f, Palette.White.Faded(0.7f));
        canvas.Turned(OverlayKind.Shape, middle, new Vector2(0.5f, canvas.Height * 0.09f), 0f, Palette.White.Faded(0.7f));
    }

    /// <summary>The wave, or the place, and how the fight stands.</summary>
    private static void DrawState(Canvas canvas, OutpostSession session, PlayerCombat combat)
    {
        Span<char> title = stackalloc char[32];
        Span<char> line = stackalloc char[64];
        int titleLength;
        int length;
        string kills = combat.Kills == 1 ? "KILL" : "KILLS";
        string low = session.Player.IsCrouched ? "  ·  CROUCHED" : "";
        if (session.Waves is WaveMode waves)
        {
            title.TryWrite($"WAVE {Math.Max(1, waves.Wave):00} / {waves.Waves:00}", out titleLength);
            line.TryWrite($"{waves.Alive} {(waves.Alive == 1 ? "HOSTILE" : "HOSTILES")}  ·  {combat.Kills} {kills}{low}", out length);
        }
        else
        {
            title.TryWrite($"OUTPOST 07", out titleLength);
            line.TryWrite($"{combat.Kills} {kills}{low}", out length);
        }

        title = title[..titleLength];
        line = line[..length];
        float width = MathF.Max(canvas.Measure(TextStyle.Label, title), canvas.Measure(TextStyle.Small, line)) + 32f;
        float right = canvas.Width * 0.97f;
        float top = canvas.Height * 0.04f;
        float first = canvas.LineHeight(TextStyle.Label);
        canvas.Box(right - width, top, width, first + 6f + canvas.LineHeight(TextStyle.Small) + 24f, PanelColor);
        canvas.Text(right - 16f, top + 12f, TextStyle.Label, title, Palette.Gold, TextAlign.Right);
        canvas.Text(right - 16f, top + 18f + first, TextStyle.Small, line, Palette.White, TextAlign.Right);
    }

    private static void DrawHealth(Canvas canvas, PlayerHealth health)
    {
        // White when healthy, orange when hurt, red when close to death.
        Vector4 tone = health.Health < 31f ? Palette.Tomato : health.Health < 61f ? Palette.Orange : Palette.White;
        float left = canvas.Width * SidePart;
        float bar = (canvas.Height * (1f - FootPart)) - 6f;
        float line = bar - 4f;
        float width = Number(canvas, left, line - canvas.LineHeight(TextStyle.Large), TextStyle.Large, (int)MathF.Ceiling(health.Health), tone, TextAlign.Left);
        canvas.Text(left + width + 8f, line - canvas.LineHeight(TextStyle.Small) - 8f, TextStyle.Small, "HP", Palette.White, hasShadow: true);
        canvas.Box(left, bar, BarWidth, 6f, Track);
        canvas.Box(left, bar, BarWidth * health.Health / PlayerHealth.Full, 6f, tone);
    }

    private static void DrawGun(Canvas canvas, PlayerWeapon weapon)
    {
        int capacity = weapon.Definition.MagazineCapacity;
        float right = canvas.Width * (1f - SidePart);
        float bar = (canvas.Height * (1f - FootPart)) - 8f;
        float line = bar - 6f;
        float small = canvas.LineHeight(TextStyle.Small);
        float large = canvas.LineHeight(TextStyle.Large);
        Span<char> reserve = stackalloc char[16];
        reserve.TryWrite($"/ {weapon.Reserve}", out int length);
        float width = canvas.Text(right, line - small - 8f, TextStyle.Small, reserve[..length], Palette.White, TextAlign.Right, hasShadow: true);
        Number(canvas, right - width - 8f, line - large, TextStyle.Large, weapon.Magazine, Palette.White, TextAlign.Right);
        canvas.Text(right, line - large - small + 4f, TextStyle.Small, weapon.Definition.Label, Palette.White, TextAlign.Right, hasShadow: true);

        // One mark for every round. A big box would show one for several.
        const float gap = 2.5f;
        int ticks = Math.Min(capacity, MostTicks);
        float tick = (BarWidth + gap) / ticks;
        Vector4 full = weapon.Magazine * 4 <= capacity ? Palette.Tomato : Palette.White;
        for (int i = 0; i < ticks; i++)
        {
            canvas.Box(right - BarWidth + (i * tick), bar, tick - gap, 8f, i * capacity < weapon.Magazine * ticks ? full : Palette.White.Faded(0.2f));
        }
    }

    /// <summary>An arc towards everybody who is about to notice the player, redder the surer they are.</summary>
    private static void DrawNotices(Canvas canvas, OutpostSession session)
    {
        Span<Vector2> sides = stackalloc Vector2[MostNotices];
        int count = 0;
        Guard[] guards = session.Squad!.Guards;
        // The surest first. Several on one side share a single arc.
        for (float below = float.MaxValue; count < MostNotices;)
        {
            Guard? surest = null;
            foreach (Guard guard in guards)
            {
                if (SurenessOf(guard) < below && SurenessOf(guard) > MathF.Max(0.04f, surest is null ? 0f : SurenessOf(surest)))
                {
                    surest = guard;
                }
            }

            if (surest is null)
            {
                return;
            }

            below = SurenessOf(surest);
            Vector2 to = surest.Body.Position - session.Player.Position;
            var side = new Vector2(Vector2.Dot(to, Right(session.Player)), Vector2.Dot(to, session.Player.Forward));
            side = side.LengthSquared() > 1e-6f ? Vector2.Normalize(side) : Vector2.UnitY;
            bool isNew = true;
            for (int i = 0; i < count; i++)
            {
                isNew &= Vector2.Dot(sides[i], side) < 0.86f;
            }

            if (!isNew)
            {
                continue;
            }

            sides[count++] = side;
            Vector4 color = Vector4.Lerp(Vector4.Lerp(Palette.White, Palette.Gold, MathF.Min(1f, below * 2f)), Palette.Tomato, Math.Clamp((below * 2f) - 1f, 0f, 1f));
            canvas.TurnedPicture(Icon.Notice, new Vector2(canvas.Width, canvas.Height) / 2f, NoticeWidth, MathF.Atan2(side.X, side.Y), color.Faded(0.35f + (0.65f * below)));
        }
    }

    private static float SurenessOf(Guard guard) =>
        !guard.Body.IsAlive || guard.Alert == GuardAlert.Fight ? 0f
        : guard.Alert == GuardAlert.Search ? MathF.Max(0.5f, guard.Awareness) : guard.Awareness;

    private static void DrawCrosshair(Canvas canvas, PlayerController player, PlayerCombat combat)
    {
        PlayerWeapon weapon = combat.Weapon;
        Vector2 middle = new Vector2(canvas.Width, canvas.Height) / 2f;
        bool isAimed = weapon.Aim > 0.8f;
        bool isBusy = weapon.IsReloading || combat.IsSwitching;
        if (!isAimed && !isBusy)
        {
            // As wide as shots may stray, at a field of view near the usual one.
            float open = 6.5f + (weapon.Spread * 650f) + (weapon.Recoil * 4f) + (player.Sprint * 8f);
            for (int i = 0; i < 4; i++)
            {
                Vector2 way = i switch { 0 => Vector2.UnitX, 1 => -Vector2.UnitX, 2 => Vector2.UnitY, _ => -Vector2.UnitY };
                Vector2 half = i < 2 ? new Vector2(3.5f, 1f) : new Vector2(1f, 3.5f);
                canvas.Turned(OverlayKind.Shape, middle + (way * open), half + Vector2.One, 0f, new Vector4(0f, 0f, 0f, 0.35f));
                canvas.Turned(OverlayKind.Shape, middle + (way * open), half, 0f, Palette.White.Faded(0.9f));
            }
        }

        if (!isBusy && !weapon.IsScoped)
        {
            canvas.Disc(middle, 3.7f, new Vector4(0f, 0f, 0f, isAimed ? 0.85f : 0.45f));
            canvas.Disc(middle, 2.5f, isAimed ? SightRed : Palette.White);
        }

        (PlayerCombat.HitMark mark, float left) = combat.LastMark;
        if (left > 0f)
        {
            Vector4 color = mark switch { PlayerCombat.HitMark.Head => HeadMark, PlayerCombat.HitMark.Kill => KillMark, _ => Palette.White };
            canvas.TextIn(middle.X, middle.Y - 30f, 60f, TextStyle.Banner, "×", color.Faded(MathF.Min(1f, left / 0.07f)), TextAlign.Middle);
        }
    }

    /// <summary>One short line about the gun or the next wave.</summary>
    private static void DrawNote(Canvas canvas, WaveMode? waves, PlayerWeapon weapon)
    {
        Span<char> buffer = stackalloc char[32];
        scoped ReadOnlySpan<char> note = "";
        if (weapon.IsReloading)
        {
            note = "RELOADING";
        }
        else if (waves is { UntilNext: > 0f, Wave: > 0 })
        {
            buffer.TryWrite($"WAVE {waves.Wave + 1} IN {(int)MathF.Ceiling(waves.UntilNext)}", out int length);
            note = buffer[..length];
        }
        else if (weapon.Magazine == 0)
        {
            note = weapon.Reserve > 0 ? "PRESS R TO RELOAD" : "NO AMMO";
        }

        if (note.IsEmpty)
        {
            return;
        }

        // On a dark strip of its own, since the gun and the hands lie behind it.
        float width = canvas.Measure(TextStyle.Small, note) + 24f;
        float top = canvas.Height * 0.65f;
        canvas.Box((canvas.Width - width) / 2f, top - 4f, width, canvas.LineHeight(TextStyle.Small) + 8f, NoteColor);
        canvas.Text(canvas.Width / 2f, top, TextStyle.Small, note, Palette.White, TextAlign.Middle);
    }

    private static void DrawBanner(Canvas canvas, WaveMode waves)
    {
        (string title, string line, float left) = waves.Banner;
        float opacity = Math.Clamp(MathF.Min(left * 3f, (WaveMode.BannerSeconds - left) * 6f), 0f, 1f);
        if (opacity <= 0f)
        {
            return;
        }

        float top = canvas.Height * 0.13f;
        canvas.Text(canvas.Width / 2f, top, TextStyle.Banner, title, Palette.White.Faded(opacity), TextAlign.Middle, hasShadow: true);
        canvas.Text(canvas.Width / 2f, top + canvas.LineHeight(TextStyle.Banner), TextStyle.Label, line, Palette.Gold.Faded(opacity), TextAlign.Middle, 2.25f, hasShadow: true);
    }

    private static Vector2 Right(PlayerController player) => Engine.Mathematics.PlanarOrientation.GetRight(player.YawRadians);

    // Writing a number into a string every frame would leave garbage behind.
    private static float Number(Canvas canvas, float x, float y, TextStyle style, int number, Vector4 color, TextAlign align)
    {
        Span<char> digits = stackalloc char[11];
        number.TryFormat(digits, out int length);
        return canvas.Text(x, y, style, digits[..length], color, align, 0f, hasShadow: true);
    }
}
