using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Game.AI;
using Dustline.Game.Characters.Player;
using Dustline.Game.Combat;
using Dustline.Game.Weapons;
using Dustline.Game.World;

namespace Dustline.Game.UI;

/// <summary>What the player sees over the picture while playing.</summary>
/// <remarks>
/// Words and colours follow <c>GameInRust/native/src/hud.rs</c>. The owner chose a calm layout after Project IGI: a body
/// that empties, and the gun with its name and rounds.
/// </remarks>
internal static class Hud
{
    private const float Edge = 32f;
    private const float BarWidth = 104f;
    private const int HealthCells = 10;
    private const float LostOpacity = 0.45f;
    private const int MostTicks = 30;
    private const int MostNotices = 4;
    private const float NoticeWidth = 260f;
    private static readonly Vector4 NoteColor = new(0.027f, 0.067f, 0.094f, 0.65f);
    private static readonly Vector4 Black = new(0f, 0f, 0f, 1f);
    private static readonly Vector4 Shade = new(0f, 0f, 0f, 0.55f);
    private static readonly Vector4 HeadMark = new(1f, 0.745f, 0.208f, 1f);
    private static readonly Vector4 KillMark = new(1f, 0.333f, 0.2f, 1f);
    private static readonly Vector4 SightRed = new(1f, 0.204f, 0.125f, 1f);

    /// <param name="canvas">Where to draw.</param>
    /// <param name="session">What is going on.</param>
    /// <param name="camera">What this frame is seen through, for marks that hang over a place.</param>
    public static void Draw(Canvas canvas, OutpostSession session, in FirstPersonCamera camera)
    {
        if (session.Scene is RaidScene film)
        {
            DrawFilm(canvas, session, film);
            return;
        }

        if (session.Combat is not PlayerCombat combat || !session.Health.IsAlive)
        {
            return;
        }

        if (session.Raid?.Work is float work)
        {
            DrawScreen(canvas, session, work);
            return;
        }

        if (combat.Weapon.IsScoped)
        {
            DrawScope(canvas);
        }

        Radar.Draw(canvas, new Vector2(Edge + Radar.Radius), session);
        DrawHealth(canvas, session.Health, session.Player.IsCrouched);
        DrawGun(canvas, combat);
        DrawGrenades(canvas, session.Grenades, session.Squad!.PlayerEye, camera);
        DrawCarried(canvas, combat);
        DrawNotices(canvas, session);
        DrawCrosshair(canvas, session.Player, combat);
        DrawNote(canvas, session, combat.Weapon);
        if (session.Waves is WaveMode waves)
        {
            DrawWave(canvas, waves);
            DrawBanner(canvas, waves.Banner);
        }

        if (session.Raid is RaidMode raid)
        {
            DrawGoal(canvas, raid);
            if (raid.IsAway && !combat.Weapon.IsScoped)
            {
                DrawMarker(canvas, session, raid.Current!, camera);
            }

            DrawLine(canvas, raid.Speaking);
            DrawBanner(canvas, raid.Banner);
        }
    }

    /// <summary>Black bars above and below, and over the first picture the name of the place.</summary>
    private static void DrawFilm(Canvas canvas, OutpostSession session, RaidScene film)
    {
        float bar = canvas.Height * 0.11f * film.Bars;
        canvas.Box(0f, 0f, canvas.Width, bar, Black);
        canvas.Box(0f, canvas.Height - bar, canvas.Width, bar, Black);
        if (film.Line is RaidPlan.RadioLine line)
        {
            // In the black below the picture, so that nothing covers it.
            float label = canvas.LineHeight(TextStyle.Label);
            float top = canvas.Height - bar + ((bar - label - canvas.LineHeight(TextStyle.Body)) / 2f);
            canvas.Text(canvas.Width / 2f, top, TextStyle.Label, line.Speaker, Palette.Gold, TextAlign.Middle, 1.1f);
            canvas.Text(canvas.Width / 2f, top + label + 1f, TextStyle.Body, line.Words, Palette.White, TextAlign.Middle, 0f);
        }

        if (film.ShowsPlace)
        {
            float opacity = Math.Clamp((film.PartSeconds - 0.6f) * 2f, 0f, 1f);
            float left = canvas.Width * 0.05f;
            float foot = canvas.Height * 0.86f - canvas.LineHeight(TextStyle.Body);
            canvas.Text(left, foot, TextStyle.Body, session.RaidPlan.Location, Palette.Pale.Faded(opacity), spacing: 0f, hasShadow: true);
            canvas.Text(left, foot - canvas.LineHeight(TextStyle.Large), TextStyle.Large, session.RaidPlan.Name, Palette.White.Faded(opacity), spacing: 0.75f, hasShadow: true);
        }
    }

    /// <summary>The screen of a computer: the pictures of the cameras go out one after the other.</summary>
    private static void DrawScreen(Canvas canvas, OutpostSession session, float work)
    {
        float near = MathF.Max(0f, (session.Raid!.AtScreen - 0.9f) * 10f);
        int count = Math.Max(1, session.Cameras?.Count ?? 0);
        // The lit part of the screen, seen from right before it.
        float middle = canvas.Width / 2f;
        float half = canvas.Height * 0.5f;
        canvas.Box(middle - half, canvas.Height * 0.262f, half * 2f, canvas.Height * 0.525f, new Vector4(0.012f, 0.035f, 0.04f, 0.97f * near));
        float width = canvas.Height * 0.74f;
        float left = (canvas.Width - width) / 2f;
        float top = canvas.Height * 0.37f;
        const float gap = 14f;
        float each = (width - ((count - 1) * gap)) / count;
        float height = each * 0.62f;
        for (int i = 0; i < count; i++)
        {
            float x = left + (i * (each + gap));
            bool isOn = work < (i + 1f) / (count + 0.5f);
            canvas.Box(x, top, each, height, (isOn ? new Vector4(0.05f, 0.35f, 0.3f, 1f) : new Vector4(0.02f, 0.03f, 0.03f, 1f)).Faded(near));
            float line = top + ((work * 9f % 1f) * height);
            canvas.Box(x, isOn ? line : top + (height / 2f), each, 2f, (isOn ? new Vector4(0.5f, 1f, 0.85f, 0.7f) : new Vector4(1f, 0.33f, 0.2f, 0.9f)).Faded(near));
            canvas.Box(x, top, each, height, (isOn ? Palette.White : Palette.Tomato).Faded(0.7f * near), border: 1.5f);
        }

        float bar = top + height + 26f;
        canvas.Box(left, bar, width, 9f, Palette.White.Faded(0.25f * near));
        canvas.Box(left, bar, width * work, 9f, Palette.Amber.Faded(near));
    }

    /// <summary>What is seen through a telescope: a round picture with fine lines across.</summary>
    private static void DrawScope(Canvas canvas)
    {
        canvas.Scope(canvas.Height * 0.43f);
        Vector2 middle = new Vector2(canvas.Width, canvas.Height) / 2f;
        canvas.Turned(OverlayKind.Shape, middle, new Vector2(canvas.Height * 0.16f, 0.5f), 0f, Palette.White.Faded(0.7f));
        canvas.Turned(OverlayKind.Shape, middle, new Vector2(0.5f, canvas.Height * 0.09f), 0f, Palette.White.Faded(0.7f));
    }

    /// <summary>The wave and how many are left of it. A patrol has nothing to count.</summary>
    private static void DrawWave(Canvas canvas, WaveMode waves)
    {
        Span<char> line = stackalloc char[32];
        line.TryWrite($"{waves.Alive} {(waves.Alive == 1 ? "HOSTILE" : "HOSTILES")}", out int length);
        float right = canvas.Width - Edge;
        float width = canvas.Text(right, Edge, TextStyle.Small, line[..length], Palette.White, TextAlign.Right, hasShadow: true);
        if (waves.IsEndless)
        {
            line.TryWrite($"WAVE {Math.Max(1, waves.Wave):00}", out length);
        }
        else
        {
            line.TryWrite($"WAVE {Math.Max(1, waves.Wave):00} / {waves.Waves:00}", out length);
        }

        canvas.Text(right - width - 16f, Edge, TextStyle.Small, line[..length], Palette.Gold, TextAlign.Right, hasShadow: true);
    }

    /// <summary>Which step is due and what it asks for, where the waves show how many are left.</summary>
    private static void DrawGoal(Canvas canvas, RaidMode raid)
    {
        if (raid.Current is not RaidPlan.Step step)
        {
            return;
        }

        Span<char> line = stackalloc char[32];
        float right = canvas.Width - Edge;
        int length;
        if (raid.SecondsLeft > 0)
        {
            line.TryWrite($"{raid.StepNumber + 1:00} / {raid.StepCount:00}   {raid.SecondsLeft} S", out length);
        }
        else
        {
            line.TryWrite($"{raid.StepNumber + 1:00} / {raid.StepCount:00}", out length);
        }

        // On a strip of its own, or it would be lost against the sky.
        float count = canvas.LineHeight(TextStyle.Small);
        float goal = canvas.LineHeight(TextStyle.Button);
        float width = MathF.Max(canvas.Measure(TextStyle.Button, step.Text), canvas.Measure(TextStyle.Small, line[..length])) + 28f;
        canvas.Box(right - width, Edge - 8f, width, count + goal + 20f, NoteColor);
        canvas.Text(right - 14f, Edge, TextStyle.Small, line[..length], Palette.Gold, TextAlign.Right);
        canvas.Text(right - 14f, Edge + count + 4f, TextStyle.Button, step.Text, Palette.White, TextAlign.Right);
    }

    /// <summary>A diamond over the place of the step with the distance. Out of view it waits at the edge on that side.</summary>
    private static void DrawMarker(Canvas canvas, OutpostSession session, RaidPlan.Step step, in FirstPersonCamera camera)
    {
        const float height = 1.8f;
        var place = new Vector3(step.Place.X, session.CollisionWorld.GroundHeight(step.Place) + height, step.Place.Y);
        Vector3 seen = Vector3.Transform(place, camera.CreateViewMatrix());
        float ahead = MathF.Max(MathF.Abs(seen.Z), 0.05f);
        Vector2 at = new Vector2(seen.X, -seen.Y) * (camera.HorizontalFocalScale * canvas.Width / ahead);
        // It stays clear of the goal, the body and the gun in the corners.
        var room = new Vector2((canvas.Width / 2f) - 60f, canvas.Height * 0.22f);
        float over = MathF.Max(MathF.Abs(at.X) / room.X, MathF.Abs(at.Y) / room.Y);
        if (seen.Z > 0f || over > 1f)
        {
            at /= MathF.Max(over, 1e-4f);
        }

        at += new Vector2(canvas.Width, canvas.Height) / 2f;
        canvas.Turned(OverlayKind.Shape, at, new Vector2(6.5f), MathF.PI / 4f, Shade);
        canvas.Turned(OverlayKind.Shape, at, new Vector2(4.8f), MathF.PI / 4f, Palette.Gold);
        Span<char> meters = stackalloc char[16];
        meters.TryWrite($"{(int)MathF.Round(Vector2.Distance(session.Player.Position, step.Place))} M", out int length);
        canvas.Text(at.X, at.Y + 10f, TextStyle.Label, meters[..length], Palette.White, TextAlign.Middle, hasShadow: true);
    }

    /// <summary>Who speaks and what they say, on a dark strip.</summary>
    private static void DrawLine(Canvas canvas, RaidPlan.RadioLine? spoken)
    {
        if (spoken is not RaidPlan.RadioLine line)
        {
            return;
        }

        float middle = canvas.Width / 2f;
        float label = canvas.LineHeight(TextStyle.Label);
        float words = canvas.LineHeight(TextStyle.Body);
        float top = canvas.Height * 0.76f;
        float width = MathF.Max(canvas.Measure(TextStyle.Body, line.Words, 0f), canvas.Measure(TextStyle.Label, line.Speaker, 1.1f)) + 32f;
        canvas.Box(middle - (width / 2f), top - 8f, width, label + words + 18f, NoteColor);
        canvas.Text(middle, top, TextStyle.Label, line.Speaker, Palette.Gold, TextAlign.Middle, 1.1f);
        canvas.Text(middle, top + label + 2f, TextStyle.Body, line.Words, Palette.White, TextAlign.Middle, 0f);
    }

    /// <summary>A body that empties from the head down, standing or kneeling like the player, and the exact number.</summary>
    private static void DrawHealth(Canvas canvas, PlayerHealth health, bool kneels)
    {
        // White when healthy, orange when hurt, red when close to death.
        Vector4 tone = health.Health < 31f ? Palette.Tomato : health.Health < 61f ? Palette.Orange : Palette.White;
        float foot = canvas.Height - Edge;
        float part = Math.Clamp(health.Health / PlayerHealth.Full, 0f, 1f);
        float beside = Edge;
        if (canvas.HasOutlines)
        {
            int stance = kneels ? Silhouettes.Kneeling : Silhouettes.Standing;
            float room = MathF.Max(canvas.SizeOfOutline(Silhouettes.Standing).X, canvas.SizeOfOutline(Silhouettes.Kneeling).X);
            Vector2 size = canvas.SizeOfOutline(stance);
            float left = Edge + ((room - size.X) / 2f);
            if (part < 1f)
            {
                canvas.Outline(stance, left, foot - size.Y, 1f, new Vector4(0f, 0f, 0f, LostOpacity), 0f, 1f - part);
            }

            canvas.Outline(stance, left, foot - size.Y, 1f, tone, 1f - part, 1f);
            beside += room + 12f;
        }

        // Ten parts, so that the loss can be read without its colour.
        const float gap = 2f;
        const float cell = (BarWidth + gap) / HealthCells;
        float bar = foot - 8f;
        canvas.Box(beside - 1f, bar - 1f, BarWidth + 2f, 8f, Shade);
        for (int i = 0; i < HealthCells; i++)
        {
            float filled = Math.Clamp((part * HealthCells) - i, 0f, 1f);
            canvas.Box(beside + (i * cell), bar, cell - gap, 6f, Palette.White.Faded(0.15f));
            canvas.Box(beside + (i * cell), bar, (cell - gap) * filled, 6f, tone);
        }

        // Always white: the screen itself turns red with the wounds.
        Number(canvas, beside, bar - 2f - canvas.LineHeight(TextStyle.Item), TextStyle.Item, (int)MathF.Ceiling(health.Health), Palette.White, TextAlign.Left);
    }

    /// <summary>What can be thrown, beside the health, and a warning when a live one lies near.</summary>
    private static void DrawGrenades(Canvas canvas, Grenades? grenades, Vector3 eye, FirstPersonCamera camera)
    {
        if (grenades is null)
        {
            return;
        }

        float x = Edge + 232f;
        float y = canvas.Height - Edge - canvas.LineHeight(TextStyle.Strong);
        Count(canvas, x, y, "G", grenades.Frags);
        Count(canvas, x + 52f, y, "F", grenades.Flashes);
        if (grenades.Nearest(eye, 6.5f) is Vector3 near)
        {
            Vector3 to = near - camera.WorldPosition;
            float side = MathF.Atan2(Vector3.Dot(to, Vector3.Normalize(Vector3.Cross(camera.Forward3D, Vector3.UnitY))), Vector3.Dot(to, camera.Forward3D));
            canvas.Text((canvas.Width / 2f) + (MathF.Sin(side) * canvas.Height * 0.2f), (canvas.Height / 2f) - (MathF.Cos(side) * canvas.Height * 0.2f),
                TextStyle.Strong, "GRENADE", Palette.Tomato, TextAlign.Middle, 1.5f, hasShadow: true);
        }

        if (grenades.Dazzle > 0f)
        {
            canvas.Box(0f, 0f, canvas.Width, canvas.Height, Vector4.One.Faded(MathF.Min(1f, grenades.Dazzle * 1.25f)));
        }

        static void Count(Canvas canvas, float right, float y, string key, int count)
        {
            Vector4 tone = count > 0 ? Palette.White : Palette.White.Faded(0.35f);
            float width = canvas.Text(right, y, TextStyle.Strong, key, Palette.Gold.Faded(count > 0 ? 1f : 0.35f), TextAlign.Right, hasShadow: true);
            Number(canvas, right - width - 6f, y, TextStyle.Strong, count, tone, TextAlign.Right);
        }
    }

    /// <summary>The gun in the hands: its picture, its name, what is loaded and what is left.</summary>
    private static void DrawGun(Canvas canvas, PlayerCombat combat)
    {
        PlayerWeapon weapon = combat.Weapon;
        int capacity = weapon.Definition.MagazineCapacity;
        float right = canvas.Width - Edge;
        float bar = canvas.Height - Edge - 8f;
        Vector4 tone = weapon.Magazine * 4 <= capacity ? Palette.Tomato : Palette.White;

        // One mark for every round. A big box would show one for several.
        const float gap = 1.6f;
        int ticks = Math.Min(capacity, MostTicks);
        float tick = (BarWidth + gap) / ticks;
        canvas.Box(right - BarWidth - 1f, bar - 1f, BarWidth + 2f, 8f, Shade);
        for (int i = 0; i < ticks; i++)
        {
            canvas.Box(right - BarWidth + (i * tick), bar, tick - gap, 6f, i * capacity < weapon.Magazine * ticks ? tone : Palette.White.Faded(0.15f));
        }

        Span<char> reserve = stackalloc char[16];
        reserve.TryWrite($"/ {weapon.Reserve}", out int length);
        float line = bar - 2f - canvas.LineHeight(TextStyle.Item);
        float small = canvas.LineHeight(TextStyle.Small);
        float width = canvas.Text(right, line + canvas.LineHeight(TextStyle.Item) - small - 3f, TextStyle.Small, reserve[..length], Palette.White, TextAlign.Right, hasShadow: true);
        Number(canvas, right - width - 6f, line, TextStyle.Item, weapon.Magazine, tone, TextAlign.Right);
        float label = canvas.Text(right, line - small, TextStyle.Small, weapon.Definition.Label, Palette.White, TextAlign.Right, hasShadow: true);
        if (combat.TakesSilencer)
        {
            canvas.Text(right - label - 10f, line - small, TextStyle.Small, weapon.IsSilenced ? "SILENCER ON" : "T  SILENCER",
                weapon.IsSilenced ? Palette.Amber : Palette.Pale, TextAlign.Right, hasShadow: true);
        }

        if (canvas.HasOutlines)
        {
            int gun = Silhouettes.FirstGun + combat.Slot;
            Vector2 size = canvas.SizeOfOutline(gun);
            canvas.Outline(gun, right - size.X, line - small - 4f - size.Y, 1f, Palette.White);
        }
    }

    /// <summary>For a moment after a change every carried gun, with the key it lies on and all its rounds.</summary>
    private static void DrawCarried(Canvas canvas, PlayerCombat combat)
    {
        float opacity = Math.Clamp(MathF.Min(combat.SinceChange / PlayerCombat.GunsAppearSeconds,
            (PlayerCombat.GunsShownSeconds - combat.SinceChange) / 0.3f), 0f, 1f);
        if (!canvas.HasOutlines || opacity <= 0f)
        {
            return;
        }

        const float size = 0.56f;
        const float width = 80f;
        const float key = 12f;
        float left = Edge + (2f * Radar.Radius) + 24f;
        for (int i = 0; i < combat.GunCount; i++)
        {
            if (!combat.Owns(i))
            {
                continue;
            }

            PlayerWeapon weapon = combat.GunAt(i);
            Vector4 color = Palette.White.Faded(opacity * (i == combat.WantedSlot ? 1f : 0.7f));
            float half = canvas.SizeOfOutline(Silhouettes.FirstGun + i).Y * (size / 2f);
            Number(canvas, left, Edge + 3f, TextStyle.Small, i + 1, i == combat.WantedSlot ? Palette.Gold.Faded(opacity) : color, TextAlign.Left);
            canvas.Outline(Silhouettes.FirstGun + i, left + key, Edge + 12f - half, size, color);
            Number(canvas, left + key, Edge + 26f, TextStyle.Small, weapon.Magazine + weapon.Reserve, color, TextAlign.Left);
            left += width;
        }
    }

    /// <summary>An arc towards everybody who is about to notice the player, redder the surer they are.</summary>
    private static void DrawNotices(Canvas canvas, OutpostSession session)
    {
        if (session.Cameras?.Nearest is { Awareness: > 0.04f } camera)
        {
            Vector2 way = new Vector2(camera.Place.X, camera.Place.Z) - session.Player.Position;
            canvas.TurnedPicture(Icon.Notice, new Vector2(canvas.Width, canvas.Height) / 2f, NoticeWidth * 0.86f,
                MathF.Atan2(Vector2.Dot(way, Right(session.Player)), Vector2.Dot(way, session.Player.Forward)),
                Vector4.Lerp(Palette.White, Palette.Tomato, camera.Awareness).Faded(0.35f + (0.65f * camera.Awareness)));
        }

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
            float open = 5f + (weapon.Spread * 650f) + (weapon.Recoil * 4f);
            for (int i = 0; i < 4; i++)
            {
                Vector2 way = i switch { 0 => Vector2.UnitX, 1 => -Vector2.UnitX, 2 => Vector2.UnitY, _ => -Vector2.UnitY };
                Vector2 half = i < 2 ? new Vector2(2.6f, 0.8f) : new Vector2(0.8f, 2.6f);
                canvas.Turned(OverlayKind.Shape, middle + (way * open), half + Vector2.One, 0f, new Vector4(0f, 0f, 0f, 0.55f));
                canvas.Turned(OverlayKind.Shape, middle + (way * open), half, 0f, Palette.White.Faded(0.9f));
            }
        }

        if (isAimed && !isBusy && !weapon.IsScoped)
        {
            canvas.Disc(middle, 3.7f, new Vector4(0f, 0f, 0f, 0.85f));
            canvas.Disc(middle, 2.5f, SightRed);
        }

        (PlayerCombat.HitMark mark, float left) = combat.LastMark;
        if (left > 0f)
        {
            Vector4 color = mark switch { PlayerCombat.HitMark.Head => HeadMark, PlayerCombat.HitMark.Kill => KillMark, _ => Palette.White };
            canvas.TextIn(middle.X, middle.Y - 30f, 60f, TextStyle.Banner, "×", color.Faded(MathF.Min(1f, left / 0.07f)), TextAlign.Middle);
        }
    }

    /// <summary>One short line about the gun, what can be done here, or the next wave.</summary>
    private static void DrawNote(Canvas canvas, OutpostSession session, PlayerWeapon weapon)
    {
        Span<char> buffer = stackalloc char[32];
        scoped ReadOnlySpan<char> note = "";
        if (weapon.IsReloading)
        {
            note = "RELOADING";
        }
        else if (session.Raid is { Note.Length: > 0 } burning)
        {
            note = burning.Note;
        }
        else if (session.Raid is { Prompt.Length: > 0 } raid)
        {
            note = raid.Prompt;
        }
        else if (session.Crates is { Note.Length: > 0 } crates)
        {
            note = crates.Note;
        }
        else if (session.Waves is { UntilNext: > 0f, Wave: > 0 } waves)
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

    private static void DrawBanner(Canvas canvas, (string Title, string Line, float SecondsLeft) banner)
    {
        (string title, string line, float left) = banner;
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
