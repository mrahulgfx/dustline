using System.Numerics;
using Dustline.Engine.Rendering;

namespace Dustline.Game.UI;

/// <summary>Where text lies from the place it is given.</summary>
public enum TextAlign
{
    Left,
    Middle,
    Right
}

/// <summary>
/// Collects the shapes, letters and pictures of one frame. Everything is measured in units of a picture 864 high, so it
/// keeps its size on every screen.
/// </summary>
public sealed class Canvas(UiSheet sheet)
{
    /// <summary>Height of the picture everything was laid out for, as in the Rust game.</summary>
    public const float DesignHeight = 864f;

    // The widest page of the menus with its margins. On a narrow screen everything shrinks until it fits.
    private const float MenuWidth = 1420f;
    private const int MaxQuads = 2048;
    private const float LetterSpacing = 1.5f;
    private static readonly Vector4 Shade = new(0.03f, 0.05f, 0.06f, 0.85f);

    private readonly OverlayQuad[] _quads = new OverlayQuad[MaxQuads];
    private int _count;

    /// <summary>Pixels per unit.</summary>
    public float Scale { get; private set; } = 1f;

    /// <summary>Width of the picture in units.</summary>
    public float Width { get; private set; }

    /// <summary>Height of the picture in units.</summary>
    public float Height { get; private set; }

    public ArraySegment<OverlayQuad> Quads => new(_quads, 0, _count);

    /// <summary>Pixels per unit on a screen this high.</summary>
    public static float ScaleFor(int pixelHeight) => Math.Clamp(pixelHeight / DesignHeight, 0.6f, 3f);

    /// <summary>Starts an empty frame.</summary>
    /// <param name="pixelWidth">Width of the picture in pixels.</param>
    /// <param name="pixelHeight">Height of the picture in pixels.</param>
    /// <param name="isMenu">Whether a whole page of a menu has to fit.</param>
    public void Begin(int pixelWidth, int pixelHeight, bool isMenu = false)
    {
        _count = 0;
        Scale = isMenu ? MathF.Min(pixelHeight / DesignHeight, pixelWidth / MenuWidth) : ScaleFor(pixelHeight);
        Width = pixelWidth / Scale;
        Height = pixelHeight / Scale;
    }

    /// <summary>A box from its top left corner.</summary>
    public void Box(float x, float y, float width, float height, Vector4 color, float cornerRadius = 0f, float border = 0f)
    {
        var half = new Vector2(width, height) / 2f;
        Add(new Vector2(x, y) + half, half, color, OverlayKind.Shape, cornerRadius: cornerRadius, border: border);
    }

    /// <summary>A box whose opacity changes evenly from one side to the other.</summary>
    /// <param name="x">Left edge.</param>
    /// <param name="y">Top edge.</param>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <param name="color">Colour, whose own opacity applies on top.</param>
    /// <param name="from">Opacity at the left or the top.</param>
    /// <param name="to">Opacity at the right or the bottom.</param>
    /// <param name="falls">From the top to the bottom instead of from left to right.</param>
    public void Gradient(float x, float y, float width, float height, Vector4 color, float from, float to, bool falls = false)
    {
        Vector2 half = new Vector2(width, height) / 2f;
        Push(new OverlayQuad((new Vector2(x, y) + half) * Scale, half * Scale, default, color, from, to, 0f, falls ? OverlayKind.Fall : OverlayKind.Gradient));
    }

    /// <summary>Black all over but for a round window in the middle.</summary>
    public void Scope(float radius)
    {
        Vector2 half = new Vector2(Width, Height) / 2f;
        Add(half, half, new Vector4(0f, 0f, 0f, 1f), OverlayKind.Scope, cornerRadius: radius);
    }

    public void Disc(Vector2 middle, float radius, Vector4 color, float border = 0f) =>
        Add(middle, new Vector2(radius), color, OverlayKind.Shape, cornerRadius: radius, border: border);

    /// <summary>A shape round its middle, turned clockwise, and cut off at a circle if it has a radius.</summary>
    public void Turned(OverlayKind kind, Vector2 middle, Vector2 half, float turn, Vector4 color, Vector2 circle = default, float circleRadius = 0f) =>
        Add(middle, half, color, kind, new Vector4(circle, circleRadius, 0f) * Scale, turn);

    /// <summary>A picture from its top left corner. Without a height it keeps its shape.</summary>
    public float Picture(Icon icon, float x, float y, float width, Vector4 color, float height = 0f)
    {
        ref readonly UiSheet.Cell cell = ref sheet[icon];
        height = height > 0f ? height : width * cell.Size.Y / cell.Size.X;
        Vector2 half = new Vector2(width, height) / 2f;
        Push(new OverlayQuad((new Vector2(x, y) + half) * Scale, half * Scale, cell.Place, color, 0f, 0f, 0f, OverlayKind.Picture));
        return height;
    }

    /// <summary>Whether the sheet has pictures of the body and the guns.</summary>
    public bool HasOutlines => sheet.OutlineCount > 0;

    /// <summary>Size of one of <see cref="Silhouettes"/> in units.</summary>
    public Vector2 SizeOfOutline(int outline) => sheet.Outline(outline).Size / sheet.Scale;

    /// <summary>One of <see cref="Silhouettes"/> from its top left corner, or only a level part of it.</summary>
    /// <param name="outline">Which one.</param>
    /// <param name="x">Left edge of the whole picture.</param>
    /// <param name="y">Top edge of the whole picture.</param>
    /// <param name="size">Its size, 1 as it was drawn.</param>
    /// <param name="color">Tint.</param>
    /// <param name="from">Where the part begins, from 0 at the top to 1 at the bottom.</param>
    /// <param name="to">Where it ends.</param>
    public void Outline(int outline, float x, float y, float size, Vector4 color, float from = 0f, float to = 1f)
    {
        ref readonly UiSheet.Cell cell = ref sheet.Outline(outline);
        Vector2 whole = SizeOfOutline(outline) * size;
        float height = cell.Place.W - cell.Place.Y;
        var place = new Vector4(cell.Place.X, cell.Place.Y + (height * from), cell.Place.Z, cell.Place.Y + (height * to));
        Vector2 half = new Vector2(whole.X, whole.Y * (to - from)) / 2f;
        Push(new OverlayQuad((new Vector2(x, y + (whole.Y * from)) + half) * Scale, half * Scale, place, color, 0f, 0f, 0f, OverlayKind.Picture));
    }

    /// <summary>A picture round its middle, turned clockwise.</summary>
    public void TurnedPicture(Icon icon, Vector2 middle, float width, float turn, Vector4 color)
    {
        ref readonly UiSheet.Cell cell = ref sheet[icon];
        Push(new OverlayQuad(middle * Scale, new Vector2(width, width * cell.Size.Y / cell.Size.X) * (Scale / 2f), cell.Place, color, 0f, 0f, turn, OverlayKind.Picture));
    }

    /// <summary>A plate or a frame stretched to any size, with its corners left as they are.</summary>
    /// <param name="icon">The picture.</param>
    /// <param name="corner">Size of its corners in its own pixels, which are units here.</param>
    /// <param name="x">Left edge.</param>
    /// <param name="y">Top edge.</param>
    /// <param name="width">Width.</param>
    /// <param name="height">Height.</param>
    /// <param name="color">Tint.</param>
    public void Stretched(Icon icon, float corner, float x, float y, float width, float height, Vector4 color)
    {
        UiSheet.Cell cell = sheet[icon];
        var origin = new Vector2(cell.Place.X, cell.Place.Y);
        Vector2 span = new Vector2(cell.Place.Z, cell.Place.W) - origin;
        float drawn = MathF.Min(corner, MathF.Min(width, height) / 2f);
        ReadOnlySpan<float> across = [0f, drawn, width - drawn, width];
        ReadOnlySpan<float> down = [0f, drawn, height - drawn, height];
        ReadOnlySpan<float> acrossOn = [0f, corner / cell.Size.X, 1f - (corner / cell.Size.X), 1f];
        ReadOnlySpan<float> downOn = [0f, corner / cell.Size.Y, 1f - (corner / cell.Size.Y), 1f];
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                // Whole pixels, or a fine line would show between the parts.
                Vector2 low = Snap(new Vector2(x + across[column], y + down[row]) * Scale);
                Vector2 high = Snap(new Vector2(x + across[column + 1], y + down[row + 1]) * Scale);
                Vector2 lowOn = origin + (span * new Vector2(acrossOn[column], downOn[row]));
                Vector2 highOn = origin + (span * new Vector2(acrossOn[column + 1], downOn[row + 1]));
                Push(new OverlayQuad((low + high) / 2f, (high - low) / 2f, new Vector4(lowOn, highOn.X, highOn.Y), color, 0f, 0f, 0f, OverlayKind.Picture));
            }
        }
    }

    /// <summary>Height of a line of text in units.</summary>
    public float LineHeight(TextStyle style) => sheet.LineHeight(style);

    /// <summary>Writes a line of text with its top at <paramref name="y"/>.</summary>
    /// <returns>Its width in units.</returns>
    public float Text(float x, float y, TextStyle style, ReadOnlySpan<char> words, Vector4 color, TextAlign align = TextAlign.Left,
        float spacing = LetterSpacing, bool hasShadow = false)
    {
        float width = Measure(style, words, spacing);
        float left = x - (align == TextAlign.Left ? 0f : align == TextAlign.Middle ? width / 2f : width);
        if (hasShadow)
        {
            // Over the open picture letters need something dark behind them to stay readable on sand.
            Write(left + 1f, y + 1.5f, style, words, Shade with { W = Shade.W * color.W }, spacing);
        }

        Write(left, y, style, words, color, spacing);
        return width;
    }

    /// <summary>Writes a line of text into the middle of a row.</summary>
    public float TextIn(float x, float y, float rowHeight, TextStyle style, ReadOnlySpan<char> words, Vector4 color, TextAlign align = TextAlign.Left,
        float spacing = LetterSpacing) => Text(x, y + ((rowHeight - LineHeight(style)) / 2f), style, words, color, align, spacing);

    /// <summary>Width of a line of text in units.</summary>
    public float Measure(TextStyle style, ReadOnlySpan<char> words, float spacing = LetterSpacing)
    {
        float width = 0f;
        foreach (char letter in words)
        {
            width += (sheet[style, letter].Advance / sheet.Scale) + spacing;
        }

        return MathF.Max(0f, width - spacing);
    }

    private void Write(float x, float y, TextStyle style, ReadOnlySpan<char> words, Vector4 color, float spacing)
    {
        // Letters were drawn for the size of the screen at the start.
        // shortcut: a window enlarged later stretches them a little; draw the sheet again if that is ever used in earnest.
        float stretch = Scale / sheet.Scale;
        float top = MathF.Round(y * Scale);
        foreach (char letter in words)
        {
            ref readonly UiSheet.Cell cell = ref sheet[style, letter];
            if (letter != ' ')
            {
                Vector2 half = cell.Size * stretch / 2f;
                // On whole pixels they stay crisp.
                Push(new OverlayQuad(new Vector2(MathF.Round(x * Scale), top) + half, half, cell.Place, color, 0f, 0f, 0f, OverlayKind.Glyph));
            }

            x += (cell.Advance / sheet.Scale) + spacing;
        }
    }

    private static Vector2 Snap(Vector2 pixels) => new(MathF.Round(pixels.X), MathF.Round(pixels.Y));

    private void Add(Vector2 middle, Vector2 half, Vector4 color, OverlayKind kind, Vector4 cut = default, float turn = 0f,
        float cornerRadius = 0f, float border = 0f) =>
        Push(new OverlayQuad(middle * Scale, half * Scale, cut, color, cornerRadius * Scale, border * Scale, turn, kind));

    private void Push(in OverlayQuad quad)
    {
        if (_count == MaxQuads)
        {
            throw new InvalidOperationException($"The overlay needs more than {MaxQuads} shapes and letters in one frame.");
        }

        _quads[_count++] = quad;
    }
}
