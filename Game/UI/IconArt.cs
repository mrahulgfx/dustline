using System.Numerics;

namespace Dustline.Game.UI;

/// <summary>A picture on the sheet of the HUD and the menus.</summary>
public enum Icon
{
    You,
    Play,
    Compass,
    Target,
    Gear,
    Exit,
    Restart,
    Shield,
    Star,
    Eye,
    Speaker,
    Music,
    Mouse,
    Back,
    Notice,
    PlateOff,
    PlateOn,
    PlateLit,
    Frame,
    OpenFrame,
    Falcon,
    Word,
    SmallWord
}

/// <summary>Straight RGBA pixels.</summary>
internal readonly record struct RawPicture(int Width, int Height, byte[] Rgba);

/// <summary>Draws the icons, the slanted plates and the corner-cut frames of the menus.</summary>
/// <remarks>Ported shape by shape from <c>GameInRust/native/src/chart.rs</c>. Icons lie on a square of 24 units.</remarks>
internal static class IconArt
{
    private const float Far = 99f;
    private static readonly Vector2 Middle = new(12f);
    private static readonly Vector2[] StarShape =
    [
        new(12f, 17.75f), new(5.828f, 20.995f), new(7.007f, 14.122f), new(2.007f, 9.255f), new(8.907f, 8.255f),
        new(11.993f, 2.002f), new(15.079f, 8.255f), new(21.979f, 9.255f), new(16.979f, 14.122f), new(18.158f, 20.995f)
    ];

    /// <summary>A white icon for tinting.</summary>
    /// <param name="icon">Which one.</param>
    /// <param name="size">Width and height in pixels.</param>
    public static RawPicture Draw(Icon icon, int size)
    {
        Func<Vector2, float> shape = icon switch
        {
            Icon.You => p => Outline([new(12f, 1f), new(21f, 22f), new(12f, 17.5f), new(3f, 22f)], p),
            Icon.Play => p => Outline([new(6.5f, 4f), new(19.5f, 12f), new(6.5f, 20f)], p),
            Icon.Compass => p => MathF.Min(Ring(p, 8.5f), Outline([new(12f, 6.5f), new(14.5f, 12f), new(12f, 17.5f), new(9.5f, 12f)], p)),
            Icon.Target => p => MathF.Min(MathF.Min(Ring(p, 8.5f), Ring(p, 3.5f)), Strokes(p, 0.9f,
                new(12f, 2f), new(12f, 5.5f), new(12f, 18.5f), new(12f, 22f), new(2f, 12f), new(5.5f, 12f), new(18.5f, 12f), new(22f, 12f))),
            Icon.Gear => Gear,
            Icon.Exit => p => Strokes(p, 1f, new(13f, 4f), new(4.5f, 4f), new(4.5f, 4f), new(4.5f, 20f), new(4.5f, 20f), new(13f, 20f),
                new(10f, 12f), new(20f, 12f), new(16f, 8f), new(20f, 12f), new(16f, 16f), new(20f, 12f)),
            Icon.Restart => Restart,
            Icon.Shield => p => MathF.Abs(Outline([new(12f, 3f), new(19.5f, 6f), new(18.5f, 14.5f), new(12f, 21f), new(5.5f, 14.5f), new(4.5f, 6f)], p)) - 1f,
            Icon.Star => p => Outline(StarShape, p),
            Icon.Eye => Eye,
            Icon.Speaker => Speaker,
            Icon.Music => p => MathF.Min(MathF.Min(Vector2.Distance(p, new(7.5f, 17.5f)), Vector2.Distance(p, new(16.5f, 16f))) - 2.3f, Strokes(p, 0.95f,
                new(9.5f, 17.5f), new(9.5f, 6.5f), new(18.5f, 16f), new(18.5f, 5f), new(9.5f, 6.5f), new(18.5f, 5f))),
            Icon.Mouse => Mouse,
            Icon.Back => p => Strokes(p, 1.1f, new(15.5f, 5f), new(8.5f, 12f), new(8.5f, 12f), new(15.5f, 19f)),
            _ => throw new ArgumentOutOfRangeException(nameof(icon), icon, "Not an icon.")
        };

        float pixels = size / 24f;
        return Fill(size, size, p => new Vector4(1f, 1f, 1f, 0.5f - (shape(p / pixels) * pixels)));
    }

    /// <summary>A short tapering stroke at the top of a circle: somebody over there is noticing the player.</summary>
    public static RawPicture DrawNotice() => Fill(256, 256, p =>
    {
        p -= new Vector2(128f);
        float turn = MathF.Abs(MathF.Atan2(p.X, -p.Y)) / 0.22f;
        float half = 3.6f * MathF.Sqrt(MathF.Max(0f, 1f - (turn * turn)));
        return new Vector4(1f, 1f, 1f, half - MathF.Abs(p.Length() - 116f));
    });

    /// <summary>A flat plate with one cut corner, with a border of 14 for stretching. The dark one has an amber edge on the left.</summary>
    /// <param name="plate">Dark, amber, or the pale amber of what is chosen already and pointed at.</param>
    public static RawPicture DrawPlate(Icon plate)
    {
        const float w = 128f;
        const float h = 64f;
        const float c = 12f;
        Vector2[] corners = [new(1f, 1f), new(w - 1f, 1f), new(w - 1f, h - c - 1f), new(w - c - 1f, h - 1f), new(1f, h - 1f)];
        (Vector3 top, Vector3 foot) = plate switch
        {
            Icon.PlateOn => (new Vector3(255f, 184f, 44f), new Vector3(250f, 156f, 12f)),
            Icon.PlateLit => (new Vector3(255f, 222f, 138f), new Vector3(255f, 198f, 78f)),
            _ => (new Vector3(30f, 39f, 48f), new Vector3(20f, 27f, 34f))
        };
        return Fill((int)w, (int)h, p =>
        {
            float d = Outline(corners, p);
            Vector3 color = Vector3.Lerp(top, foot, Unit(p.Y / h));
            if (plate == Icon.PlateOff)
            {
                color = Vector3.Lerp(color, new Vector3(66f, 79f, 90f), Unit(1.5f + d));
                color = p.X < 5f ? new Vector3(255f, 163f, 5f) : color;
            }

            return new Vector4(color, Unit(0.5f - d) * (plate == Icon.PlateOff ? 236f : 255f)) / 255f;
        });
    }

    /// <summary>A dark panel with cut corners and amber brackets, with a border of 48 for stretching.</summary>
    /// <param name="isOpen">Only the brackets and the line, for a picture inside.</param>
    public static RawPicture DrawFrame(bool isOpen)
    {
        const float n = 160f;
        const float c = 22f;
        Vector2[] corners = [new(c + 4f, 4f), new(n - 4f, 4f), new(n - 4f, n - c - 4f), new(n - c - 4f, n - 4f), new(4f, n - 4f), new(4f, c + 4f)];
        Vector2[] brackets =
        [
            new(4f, 40f), new(4f, c + 4f), new(4f, c + 4f), new(c + 4f, 4f), new(c + 4f, 4f), new(40f, 4f),
            new(n - 40f, n - 4f), new(n - c - 4f, n - 4f), new(n - c - 4f, n - 4f), new(n - 4f, n - c - 4f), new(n - 4f, n - c - 4f), new(n - 4f, n - 40f)
        ];
        Vector2[] others =
        [
            new(n - 26f, 4f), new(n - 4f, 4f), new(n - 4f, 4f), new(n - 4f, 26f), new(4f, n - 26f), new(4f, n - 4f), new(4f, n - 4f), new(26f, n - 4f)
        ];
        return Fill((int)n, (int)n, p =>
        {
            float d = Outline(corners, p);
            float inside = Unit(0.5f - d);
            float line = Unit(1.5f - MathF.Abs(d));
            float away = Strokes(p, 0f, brackets);
            away = isOpen ? MathF.Min(away, Strokes(p, 0f, others)) : away;
            float bracket = Unit(2.6f - away);
            float glow = Unit(1f - (away / 5f)) * 0.35f;
            Vector3 color = (new Vector3(15f, 22f, 29f) - (new Vector3(4f, 6f, 7f) * Unit(p.Y / n))) * inside;
            float alpha = isOpen ? 0f : inside * 238f;
            color = Vector3.Lerp(color, new Vector3(82f, 100f, 114f), line);
            alpha = MathF.Max(alpha, line * 225f);
            color = Vector3.Lerp(color, new Vector3(255f, 163f, 5f), glow);
            alpha = MathF.Max(alpha, glow * 180f);
            color = Vector3.Lerp(color, new Vector3(255f, 168f, 10f), bracket);
            return new Vector4(color, MathF.Max(alpha, bracket * 255f)) / 255f;
        });
    }

    /// <summary>The pointer of the menus: a yellow arrow with a dark edge, its tip in the upper left corner.</summary>
    /// <param name="size">Width and height in pixels.</param>
    /// <param name="isLit">Whether it lies on something to press.</param>
    public static RawPicture DrawPointer(int size, bool isLit)
    {
        Vector2[] corners = [new(2f, 2f), new(21f, 10.5f), new(12.5f, 13f), new(9.5f, 21.5f)];
        Vector3 yellow = isLit ? new Vector3(1f, 0.95f, 0.55f) : new Vector3(1f, 0.8f, 0.08f);
        float pixels = size / 24f;
        return Fill(size, size, p =>
        {
            float d = Outline(corners, p / pixels);
            float all = Unit(((1.5f - d) * pixels) + 0.5f);
            return new Vector4(Vector3.Lerp(new Vector3(0.05f, 0.06f, 0.08f), yellow, Unit((-d * pixels) + 0.5f)), all);
        });
    }

    private static float Gear(Vector2 p)
    {
        Vector2 q = p - Middle;
        float teeth = MathF.Abs(q.Length() - (6.8f + (1.5f * MathF.Cos(MathF.Atan2(q.Y, q.X) * 8f)))) - 1.1f;
        return MathF.Min(teeth, Ring(p, 2.8f));
    }

    private static float Restart(Vector2 p)
    {
        Vector2 q = p - Middle;
        float angle = MathF.Atan2(q.Y, q.X);
        // Almost a whole turn, and the arrow where it ends.
        float arc = angle is > -3.02f and < 2.76f ? MathF.Abs(q.Length() - 8f) - 1f : Far;
        return MathF.Min(arc, Strokes(p, 1f, new(4.05f, 20f), new(4.05f, 15f), new(4.05f, 15f), new(9.05f, 15f)));
    }

    private static float Eye(Vector2 p)
    {
        var lids = new Vector2[48];
        for (int i = 0; i < 24; i++)
        {
            float t = i / 24f;
            float rise = 6f * (1f - (((2f * t) - 1f) * ((2f * t) - 1f)));
            lids[i] = new Vector2(3f + (18f * t), 12f - rise);
            lids[i + 24] = new Vector2(21f - (18f * t), 12f + rise);
        }

        return MathF.Min(MathF.Abs(Outline(lids, p)), MathF.Abs(Vector2.Distance(p, Middle) - 2f)) - 1f;
    }

    private static float Speaker(Vector2 p)
    {
        float body = MathF.Abs(Outline([new(4f, 9f), new(8.5f, 9f), new(13.5f, 5f), new(13.5f, 19f), new(8.5f, 15f), new(4f, 15f)], p)) - 0.9f;
        Vector2 q = p - new Vector2(13.5f, 12f);
        float waves = q.X > 0f && MathF.Abs(q.Y) < q.X * 1.1f
            ? MathF.Min(MathF.Abs(q.Length() - 3.6f), MathF.Abs(q.Length() - 6.5f)) - 0.85f : Far;
        return MathF.Min(body, waves);
    }

    private static float Mouse(Vector2 p)
    {
        Vector2 q = Vector2.Abs(p - Middle);
        float body = MathF.Abs(Vector2.Max(q - new Vector2(1.5f, 4f), Vector2.Zero).Length() - 4.5f) - 0.95f;
        return MathF.Min(body, Strokes(p, 0.95f, new(12f, 7f), new(12f, 10.5f)));
    }

    private static float Ring(Vector2 p, float radius) => MathF.Abs(Vector2.Distance(p, Middle) - radius) - 0.9f;

    /// <summary>Distance to the nearest of several strokes, given as pairs of ends.</summary>
    private static float Strokes(Vector2 p, float halfWidth, params ReadOnlySpan<Vector2> ends)
    {
        float near = float.MaxValue;
        for (int i = 0; i < ends.Length; i += 2)
        {
            near = MathF.Min(near, ToStroke(p, ends[i], ends[i + 1]));
        }

        return near - halfWidth;
    }

    private static float ToStroke(Vector2 p, Vector2 a, Vector2 b) =>
        Vector2.Distance(p, Vector2.Lerp(a, b, Unit(Vector2.Dot(p - a, b - a) / MathF.Max(1e-6f, (b - a).LengthSquared()))));

    /// <summary>Distance to the edge of a polygon, negative inside.</summary>
    private static float Outline(ReadOnlySpan<Vector2> corners, Vector2 p)
    {
        float near = float.MaxValue;
        bool isInside = false;
        for (int i = 0; i < corners.Length; i++)
        {
            (Vector2 a, Vector2 b) = (corners[i], corners[(i + 1) % corners.Length]);
            near = MathF.Min(near, ToStroke(p, a, b));
            isInside ^= (a.Y > p.Y) != (b.Y > p.Y) && p.X < ((b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y)) + a.X;
        }

        return isInside ? -near : near;
    }

    private static float Unit(float value) => Math.Clamp(value, 0f, 1f);

    private static RawPicture Fill(int width, int height, Func<Vector2, Vector4> colorAt)
    {
        var bytes = new byte[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            Vector4 color = Vector4.Clamp(colorAt(new Vector2((i % width) + 0.5f, (i / width) + 0.5f)), Vector4.Zero, Vector4.One) * 255f;
            (bytes[i * 4], bytes[(i * 4) + 1], bytes[(i * 4) + 2], bytes[(i * 4) + 3]) = ((byte)color.X, (byte)color.Y, (byte)color.Z, (byte)color.W);
        }

        return new RawPicture(width, height, bytes);
    }
}
