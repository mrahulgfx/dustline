using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Numerics;
using System.Runtime.InteropServices;
using Dustline.Engine.Resources.Textures;

namespace Dustline.Game.UI;

/// <summary>The sizes and weights text comes in, named after what they are for.</summary>
public enum TextStyle
{
    Credit,
    Body,
    Small,
    Label,
    Button,
    Strong,
    Item,
    Title,
    Banner,
    Large
}

/// <summary>
/// Everything the HUD and the menus are made of, drawn once into a single picture at the size the screen needs: the
/// letters, the icons, the plates and the logo.
/// </summary>
public sealed class UiSheet
{
    /// <summary>One letter or picture: its place on the sheet from 0 to 1, its cell in pixels, and how far the next letter is.</summary>
    public readonly record struct Cell(Vector4 Place, Vector2 Size, float Advance);

    private const char First = ' ';
    private const char Last = '~';
    // Beyond plain ASCII the texts of the Rust game need only these.
    private const string Extra = "·•×°";
    private const int LettersPerStyle = Last - First + 1 + 4;
    private const int SheetWidth = 2048;
    // Room around everything, so that neighbours never bleed into each other.
    private const int Margin = 2;
    private const int IconUnits = 32;

    // Height in canvas units and weight, in the order of TextStyle.
    private static readonly (float Height, bool IsBold)[] Styles =
        [(14f, false), (19f, false), (14f, true), (16f, true), (18f, true), (21f, true), (25f, true), (30f, true), (40f, true), (45f, true)];

    private static readonly (Icon Icon, string File, float Units)[] Logos =
        [(Icon.Falcon, "game-falcon.png", 132f), (Icon.Word, "game-wordmark.png", 396f), (Icon.SmallWord, "game-wordmark-small.png", 196f)];

    private readonly Cell[] _letters;
    private readonly Cell[] _icons;
    private readonly int _firstOutline = Enum.GetValues<Icon>().Length;
    private readonly float[] _lineHeights;

    private UiSheet(float scale, Cell[] letters, Cell[] icons, float[] lineHeights, DecodedTextureData picture)
    {
        Scale = scale;
        _letters = letters;
        _icons = icons;
        _lineHeights = lineHeights;
        Picture = picture;
    }

    /// <summary>Pixels per canvas unit everything was drawn for.</summary>
    public float Scale { get; }

    /// <summary>The sheet itself.</summary>
    public DecodedTextureData Picture { get; }

    public ref readonly Cell this[Icon icon] => ref _icons[(int)icon];

    /// <summary>How many pictures of <see cref="Silhouettes"/> are on it.</summary>
    public int OutlineCount => _icons.Length - _firstOutline;

    /// <summary>One of <see cref="Silhouettes"/>.</summary>
    public ref readonly Cell Outline(int outline) => ref _icons[_firstOutline + outline];

    /// <summary>A letter's cell. What the sheet does not have shows as a question mark.</summary>
    public ref readonly Cell this[TextStyle style, char letter]
    {
        get
        {
            int extra = letter is >= First and <= Last ? -1 : Extra.IndexOf(letter);
            int index = extra >= 0 ? Last - First + 1 + extra : (letter is >= First and <= Last ? letter : '?') - First;
            return ref _letters[((int)style * LettersPerStyle) + index];
        }
    }

    /// <summary>Height of a line in canvas units.</summary>
    public float LineHeight(TextStyle style) => _lineHeights[(int)style];

    /// <summary>Draws the sheet.</summary>
    /// <param name="assetsRoot">Holds <c>Fonts</c> and <c>Textures/Brand</c>.</param>
    /// <param name="scale">Pixels per canvas unit.</param>
    /// <param name="outlines">Pictures from <see cref="Silhouettes.DrawAll"/>. Without them the HUD shows neither body nor guns.</param>
    internal static UiSheet Draw(string assetsRoot, float scale, IReadOnlyList<RawPicture>? outlines = null)
    {
        using var fonts = new PrivateFontCollection();
        FontFamily Load(string file)
        {
            string path = Path.Combine(assetsRoot, "Fonts", file);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"Font not found: '{path}'.", path);
            }

            // A collection sorts its families by name, so each file gets its own look-up by difference.
            HashSet<string> known = [.. fonts.Families.Select(family => family.Name)];
            fonts.AddFontFile(path);
            return fonts.Families.FirstOrDefault(family => !known.Contains(family.Name)) ?? fonts.Families[0];
        }

        FontFamily bold = Load("Rajdhani-Bold.ttf");
        FontFamily medium = Load("Rajdhani-Medium.ttf");
        Font[] sizes = [.. Styles.Select(style => new Font(style.IsBold ? bold : medium, style.Height * scale, StyleOf(style.IsBold ? bold : medium, style.IsBold), GraphicsUnit.Pixel))];
        using var format = new StringFormat(StringFormat.GenericTypographic);
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        try
        {
            var shelves = new Shelves();
            var letters = new (Rectangle Place, float Advance)[Styles.Length * LettersPerStyle];
            var lineHeights = new float[Styles.Length];
            using (var probe = new Bitmap(1, 1))
            using (Graphics measure = Prepare(probe))
            {
                for (int i = 0; i < letters.Length; i++)
                {
                    Font font = sizes[i / LettersPerStyle];
                    float height = font.GetHeight(measure);
                    lineHeights[i / LettersPerStyle] = height / scale;
                    float advance = measure.MeasureString(LetterAt(i), font, PointF.Empty, format).Width;
                    letters[i] = (shelves.Add((int)MathF.Ceiling(advance) + (2 * Margin), (int)MathF.Ceiling(height) + (2 * Margin)), advance);
                }
            }

            RawPicture[] pictures = [.. DrawPictures(assetsRoot, scale), .. outlines ?? []];
            Rectangle[] places = [.. pictures.Select(picture => shelves.Add(picture.Width + (2 * Margin), picture.Height + (2 * Margin)))];
            int sheetHeight = shelves.Height;

            using var sheet = new Bitmap(SheetWidth, sheetHeight, PixelFormat.Format32bppArgb);
            using (Graphics draw = Prepare(sheet))
            {
                for (int i = 0; i < letters.Length; i++)
                {
                    // Some letters reach out of their line and would leave specks under others.
                    draw.SetClip(letters[i].Place);
                    draw.DrawString(LetterAt(i), sizes[i / LettersPerStyle], Brushes.White, letters[i].Place.X + Margin, letters[i].Place.Y + Margin, format);
                }
            }

            byte[] bytes = ReadRgba(sheet);
            for (int i = 0; i < pictures.Length; i++)
            {
                for (int row = 0; row < pictures[i].Height; row++)
                {
                    int to = (((places[i].Y + Margin + row) * SheetWidth) + places[i].X + Margin) * 4;
                    pictures[i].Rgba.AsSpan(row * pictures[i].Width * 4, pictures[i].Width * 4).CopyTo(bytes.AsSpan(to));
                }
            }

            Cell CellOf(Rectangle place, float advance) => new(
                new Vector4(place.Left / (float)SheetWidth, place.Top / (float)sheetHeight, place.Right / (float)SheetWidth, place.Bottom / (float)sheetHeight),
                new Vector2(place.Width, place.Height), advance);
            return new UiSheet(scale,
                [.. letters.Select(letter => CellOf(letter.Place, letter.Advance))],
                [.. places.Select(place => CellOf(Rectangle.Inflate(place, -Margin, -Margin), 0f))],
                lineHeights,
                new DecodedTextureData("ui-sheet", SheetWidth, sheetHeight, TextureColorSpace.Linear, [new TextureMipLevel(SheetWidth, sheetHeight, bytes)]));
        }
        finally
        {
            foreach (Font font in sizes)
            {
                font.Dispose();
            }
        }
    }

    /// <summary>Puts things side by side in rows from the top.</summary>
    private sealed class Shelves
    {
        private int _x;
        private int _y;
        private int _row;

        public int Height => _y + _row;

        public Rectangle Add(int width, int height)
        {
            if (_x + width > SheetWidth)
            {
                (_x, _y, _row) = (0, _y + _row, 0);
            }

            var place = new Rectangle(_x, _y, width, height);
            _x += width;
            _row = Math.Max(_row, height);
            return place;
        }
    }

    private static string LetterAt(int index)
    {
        int letter = index % LettersPerStyle;
        return (letter <= Last - First ? (char)(First + letter) : Extra[letter - (Last - First) - 1]).ToString();
    }

    private static FontStyle StyleOf(FontFamily family, bool isBold) =>
        isBold && family.IsStyleAvailable(FontStyle.Bold) && !family.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Bold : FontStyle.Regular;

    private static RawPicture[] DrawPictures(string assetsRoot, float scale)
    {
        int iconSize = (int)MathF.Ceiling(IconUnits * scale);
        return [.. Enum.GetValues<Icon>().Select(icon => icon switch
        {
            Icon.Notice => IconArt.DrawNotice(),
            Icon.PlateOff => IconArt.DrawPlate(isLit: false),
            Icon.PlateOn => IconArt.DrawPlate(isLit: true),
            Icon.Frame => IconArt.DrawFrame(isOpen: false),
            Icon.OpenFrame => IconArt.DrawFrame(isOpen: true),
            Icon.Falcon or Icon.Word or Icon.SmallWord => LoadLogo(assetsRoot, icon, scale),
            _ => IconArt.Draw(icon, iconSize)
        })];
    }

    private static RawPicture LoadLogo(string assetsRoot, Icon icon, float scale)
    {
        (_, string file, float units) = Logos.First(logo => logo.Icon == icon);
        using var original = new Bitmap(Path.Combine(assetsRoot, "Textures", "Brand", file));
        int width = (int)MathF.Round(units * scale);
        int height = (int)MathF.Round(units * scale * original.Height / original.Width);
        // Shrunk here once and well, since the sheet has no smaller versions of itself.
        using var small = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (Graphics draw = Prepare(small))
        {
            draw.InterpolationMode = InterpolationMode.HighQualityBicubic;
            draw.PixelOffsetMode = PixelOffsetMode.HighQuality;
            draw.DrawImage(original, 0, 0, width, height);
        }

        return new RawPicture(width, height, ReadRgba(small));
    }

    private static Graphics Prepare(Bitmap bitmap)
    {
        Graphics graphics = Graphics.FromImage(bitmap);
        graphics.TextRenderingHint = TextRenderingHint.AntiAlias;
        return graphics;
    }

    private static byte[] ReadRgba(Bitmap bitmap)
    {
        BitmapData data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            for (int i = 0; i < bytes.Length; i += 4)
            {
                (bytes[i], bytes[i + 2]) = (bytes[i + 2], bytes[i]);
            }

            return bytes;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
