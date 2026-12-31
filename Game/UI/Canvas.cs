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
/// Collects the shapes and letters of one frame. Everything is measured in units of a picture 864 high, so it keeps its
/// size on every screen.
/// </summary>
public sealed class Canvas(FontAtlas font)
{
    /// <summary>Height of the picture the HUD was laid out for, as in the Rust game.</summary>
    public const float DesignHeight = 864f;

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
    public void Begin(int pixelWidth, int pixelHeight)
    {
        _count = 0;
        Scale = ScaleFor(pixelHeight);
        Width = pixelWidth / Scale;
        Height = pixelHeight / Scale;
    }

    /// <summary>A box from its top left corner.</summary>
    public void Box(float x, float y, float width, float height, Vector4 color, float cornerRadius = 0f, float border = 0f)
    {
        var half = new Vector2(width, height) / 2f;
        Add(new Vector2(x, y) + half, half, color, OverlayKind.Shape, cornerRadius: cornerRadius, border: border);
    }

    public void Disc(Vector2 middle, float radius, Vector4 color, float border = 0f) =>
        Add(middle, new Vector2(radius), color, OverlayKind.Shape, cornerRadius: radius, border: border);

    /// <summary>A shape round its middle, turned clockwise, and cut off at a circle if it has a radius.</summary>
    public void Turned(OverlayKind kind, Vector2 middle, Vector2 half, float turn, Vector4 color, Vector2 circle = default, float circleRadius = 0f) =>
        Add(middle, half, color, kind, new Vector4(circle, circleRadius, 0f) * Scale, turn);

    /// <summary>Writes a line of text with its top at <paramref name="y"/>.</summary>
    /// <returns>Its width in units.</returns>
    public float Text(float x, float y, TextSize size, ReadOnlySpan<char> words, Vector4 color, TextAlign align = TextAlign.Left)
    {
        float width = Measure(size, words);
        float left = x - (align == TextAlign.Left ? 0f : align == TextAlign.Middle ? width / 2f : width);
        // A shadow keeps light letters readable on sand. Dark ones stand on gold and would only look doubled.
        if (color != Palette.Ink)
        {
            Write(left + 1f, y + 1.5f, size, words, Shade with { W = Shade.W * color.W });
        }

        Write(left, y, size, words, color);
        return width;
    }

    /// <summary>Width of a line of text in units.</summary>
    public float Measure(TextSize size, ReadOnlySpan<char> words)
    {
        float width = 0f;
        foreach (char letter in words)
        {
            width += (font[size, letter].Advance / font.Scale) + LetterSpacing;
        }

        return MathF.Max(0f, width - LetterSpacing);
    }

    private void Write(float x, float y, TextSize size, ReadOnlySpan<char> words, Vector4 color)
    {
        // Letters were drawn for the size of the screen at the start.
        // shortcut: a window enlarged later stretches them a little; bake them again if that is ever used in earnest.
        float stretch = Scale / font.Scale;
        float top = MathF.Round(y * Scale);
        foreach (char letter in words)
        {
            ref readonly FontAtlas.Glyph glyph = ref font[size, letter];
            if (letter != ' ')
            {
                Vector2 half = glyph.Cell * stretch / 2f;
                // On whole pixels they stay crisp.
                Push(new OverlayQuad(new Vector2(MathF.Round(x * Scale), top) + half, half, glyph.Picture, color, 0f, 0f, 0f, OverlayKind.Glyph));
            }

            x += (glyph.Advance / font.Scale) + LetterSpacing;
        }
    }

    private void Add(Vector2 middle, Vector2 half, Vector4 color, OverlayKind kind, Vector4 cut = default, float turn = 0f,
        float cornerRadius = 0f, float border = 0f) =>
        Push(new OverlayQuad(middle * Scale, half * Scale, cut, color, cornerRadius * Scale, border * Scale, turn, kind));

    private void Push(in OverlayQuad quad)
    {
        if (_count == MaxQuads)
        {
            throw new InvalidOperationException($"The HUD needs more than {MaxQuads} shapes and letters in one frame.");
        }

        _quads[_count++] = quad;
    }
}
