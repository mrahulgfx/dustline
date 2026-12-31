using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Numerics;
using System.Runtime.InteropServices;
using Dustline.Engine.Resources.Textures;

namespace Dustline.Game.UI;

/// <summary>The sizes text comes in.</summary>
public enum TextSize
{
    Small,
    Menu,
    Large
}

/// <summary>The letters of the HUD and the menus, drawn once into a picture at the size the screen needs.</summary>
public sealed class FontAtlas
{
    /// <summary>One letter: its place in the picture from 0 to 1, its cell in pixels and how far the next one is.</summary>
    public readonly record struct Glyph(Vector4 Picture, Vector2 Cell, float Advance);

    private const char First = ' ';
    private const char Last = '~';
    private const int LettersPerSize = Last - First + 1;
    private const int PictureWidth = 2048;
    // Room around a letter, so that neighbours never bleed into it.
    private const int Margin = 2;

    // Heights in the canvas' units, in the order of TextSize. The Rust HUD draws its sizes 1.18 times as large.
    private static readonly float[] UnitHeights = [16f, 27f, 45f];

    private readonly Glyph[] _glyphs;

    private FontAtlas(float scale, Glyph[] glyphs, DecodedTextureData picture)
    {
        Scale = scale;
        _glyphs = glyphs;
        Picture = picture;
    }

    /// <summary>Pixels per canvas unit the letters were drawn for.</summary>
    public float Scale { get; }

    /// <summary>White letters in the alpha channel.</summary>
    public DecodedTextureData Picture { get; }

    /// <summary>A letter's place. Anything outside plain ASCII shows as a question mark.</summary>
    public ref readonly Glyph this[TextSize size, char letter] =>
        ref _glyphs[((int)size * LettersPerSize) + (letter is >= First and <= Last ? letter : '?') - First];

    /// <summary>Draws the letters of a font file.</summary>
    /// <param name="fontPath">A TrueType file.</param>
    /// <param name="scale">Pixels per canvas unit.</param>
    public static FontAtlas Bake(string fontPath, float scale)
    {
        if (!File.Exists(fontPath))
        {
            throw new FileNotFoundException($"Font not found: '{fontPath}'.", fontPath);
        }

        using var collection = new PrivateFontCollection();
        collection.AddFontFile(fontPath);
        using FontFamily family = collection.Families[0];
        FontStyle style = family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
        using var format = new StringFormat(StringFormat.GenericTypographic);
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;

        // First where everything goes, then the picture that is just tall enough for it.
        var places = new Rectangle[UnitHeights.Length * LettersPerSize];
        var advances = new float[places.Length];
        Font[] fonts = [.. UnitHeights.Select(height => new Font(family, height * scale, style, GraphicsUnit.Pixel))];
        try
        {
            int x = 0;
            int y = 0;
            using (var probe = new Bitmap(1, 1))
            using (Graphics measure = Prepare(probe))
            {
                for (int size = 0; size < fonts.Length; size++)
                {
                    int height = (int)MathF.Ceiling(fonts[size].GetHeight(measure)) + (2 * Margin);
                    for (int i = 0; i < LettersPerSize; i++)
                    {
                        int index = (size * LettersPerSize) + i;
                        advances[index] = measure.MeasureString(((char)(First + i)).ToString(), fonts[size], PointF.Empty, format).Width;
                        int width = (int)MathF.Ceiling(advances[index]) + (2 * Margin);
                        if (x + width > PictureWidth)
                        {
                            x = 0;
                            y += height;
                        }

                        places[index] = new Rectangle(x, y, width, height);
                        x += width;
                    }

                    x = 0;
                    y += height;
                }
            }

            using var picture = new Bitmap(PictureWidth, y, PixelFormat.Format32bppArgb);
            using (Graphics draw = Prepare(picture))
            {
                for (int i = 0; i < places.Length; i++)
                {
                    draw.DrawString(((char)(First + (i % LettersPerSize))).ToString(), fonts[i / LettersPerSize], Brushes.White,
                        places[i].X + Margin, places[i].Y + Margin, format);
                }
            }

            var glyphs = new Glyph[places.Length];
            for (int i = 0; i < glyphs.Length; i++)
            {
                Rectangle place = places[i];
                glyphs[i] = new Glyph(
                    new Vector4(place.Left / (float)PictureWidth, place.Top / (float)y, place.Right / (float)PictureWidth, place.Bottom / (float)y),
                    new Vector2(place.Width, place.Height), advances[i]);
            }

            return new FontAtlas(scale, glyphs, new DecodedTextureData("overlay-letters", PictureWidth, y, TextureColorSpace.Linear,
                [new TextureMipLevel(PictureWidth, y, ReadPixels(picture))]));
        }
        finally
        {
            foreach (Font font in fonts)
            {
                font.Dispose();
            }
        }
    }

    private static Graphics Prepare(Bitmap bitmap)
    {
        Graphics graphics = Graphics.FromImage(bitmap);
        graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
        return graphics;
    }

    // Only the alpha counts, so it does not matter that GDI+ keeps red and blue the other way round.
    private static byte[] ReadPixels(Bitmap bitmap)
    {
        BitmapData data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            return bytes;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
