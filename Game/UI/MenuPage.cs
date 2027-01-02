using System.Numerics;

namespace Dustline.Game.UI;

/// <summary>What choosing an entry of a menu does. The number that goes with it says which level or dial is meant.</summary>
public enum MenuCommand
{
    None,
    Missions,
    Training,
    Ending,
    Raid,
    Waves,
    Settings,
    AskExit,
    Level,
    SetLevel,
    SettingsPage,
    Slide,
    AskLevel,
    Deploy,
    Resume,
    AskRestart,
    AskQuit,
    ToTitle,
    Cancel,
    Exit
}

/// <summary>
/// One page while it is drawn: the parts it is built from, and the places that can be chosen, numbered as they are added.
/// </summary>
/// <remarks>Sizes follow <c>Sheet</c> in <c>GameInRust/native/src/menus.rs</c>.</remarks>
internal sealed class MenuPage
{
    public const float ItemWidth = 404f;
    public const float ItemHeight = 56f;
    public const float NotedItemWidth = 616f;
    public const float NotedItemHeight = 104f;
    public const float ButtonHeight = 44f;
    public const float RowHeight = 56f;
    public const float RowWidth = 588f;
    public const float PanelPad = 28f;

    private const float PairGap = 24f;
    private const float PlateCorner = 14f;
    private const float FrameCorner = 48f;
    // On a slider the track lies between the icon with its label and the box with the value.
    private const float TrackFrom = 252f;
    private const float TabsFrom = 178f;
    private const float TrackLess = 358f;

    /// <summary>A place that can be chosen.</summary>
    public readonly record struct Entry(Vector2 Low, Vector2 High, MenuCommand Command, int Number)
    {
        public bool Holds(Vector2 at) => at.X >= Low.X && at.Y >= Low.Y && at.X <= High.X && at.Y <= High.Y;

        /// <summary>How far along the slider a pointer is, from 0 to 1.</summary>
        public float ShareAt(float x) => (x - Low.X - TrackFrom) / (High.X - Low.X - TrackLess);
    }

    // An entry lights up fast and goes out a little slower.
    private const float LightsWithinSeconds = 0.13f;
    private const float DimsWithinSeconds = 0.2f;
    // How far a label moves aside for the light, and a plate gives under the button.
    private const float LabelStep = 7f;
    private const float PressDepth = 2f;

    private readonly List<Entry> _entries = [];
    private readonly float[] _light = new float[32];
    private float _seconds;
    private float _waits;

    public Canvas Canvas { get; private set; } = null!;

    /// <summary>Whether the button is down on the lit entry.</summary>
    public bool IsPressed { get; set; }

    /// <summary>The entry that is lit up.</summary>
    public int Focus { get; set; }

    public IReadOnlyList<Entry> Entries => _entries;

    /// <param name="canvas">What it is drawn on.</param>
    /// <param name="seconds">Time since the last picture. A long time shows every light where it ends up.</param>
    public void Begin(Canvas canvas, float seconds)
    {
        Canvas = canvas;
        _seconds = seconds;
        _entries.Clear();
    }

    /// <summary>Forgets what could be chosen, and puts out every light.</summary>
    public void Clear()
    {
        _entries.Clear();
        _light.AsSpan().Clear();
        _waits = 0f;
        IsPressed = false;
    }

    /// <summary>How far an entry is lit, from 0 to 1.</summary>
    public float LightOf(int entry) => _light[Math.Min(entry, _light.Length - 1)];

    private float Light => LightOf(_entries.Count - 1);

    /// <summary>The falcon over the name, in the middle of a column as wide as the entries.</summary>
    /// <returns>Where the entries begin.</returns>
    public float Brand(float x, float y)
    {
        y += Canvas.Picture(Icon.Falcon, x + ((ItemWidth - 132f) / 2f), y, 132f, Vector4.One) + 12f;
        return y + Canvas.Picture(Icon.Word, x + ((ItemWidth - 396f) / 2f), y, 396f, Vector4.One) + 24f;
    }

    /// <summary>The head of a page: falcon, name and title over a line across the screen.</summary>
    public void Header(string title)
    {
        float x = Canvas.Width * 0.05f;
        float y = Canvas.Height * 0.05f;
        const float height = 44f;
        Canvas.Picture(Icon.Falcon, x, y + 9f, 38f, Vector4.One);
        Canvas.Picture(Icon.SmallWord, x + 52f, y + 11f, 196f, Vector4.One);
        Canvas.Box(x + 266f, y + 8f, 1.5f, 28f, Vector4.One.Faded(0.35f));
        Canvas.TextIn(x + 285f, y, height, TextStyle.Title, title, Palette.White, spacing: 4f);
        Canvas.Box(x, y + height + 10f, Canvas.Width * 0.9f, 1f, Vector4.One.Faded(0.18f));
        Canvas.Box(x, y + height + 10f, 240f, 2f, Palette.Amber);
    }

    /// <summary>The steps to a mission at the top right. Those behind the player lead back.</summary>
    /// <param name="at">The step the player is at, from 0.</param>
    /// <param name="names">What was chosen at each.</param>
    public void Steps(int at, ReadOnlySpan<string> names)
    {
        const float height = 38f;
        float y = (Canvas.Height * 0.05f) + 3f;
        float width = 0f;
        foreach (string name in names)
        {
            width += Canvas.Measure(TextStyle.Label, name) + 20f;
        }

        float x = (Canvas.Width * 0.95f) - width - ((names.Length - 1) * 44f);
        for (int i = 0; i < names.Length; i++)
        {
            if (i > 0)
            {
                Canvas.Box(x + 10f, y + (height / 2f), 24f, 1.5f, i <= at ? Palette.Amber : Vector4.One.Faded(0.24f));
                x += 44f;
            }

            float wide = Canvas.Measure(TextStyle.Label, names[i]) + 20f;
            bool isLit = i < at && Add(x, y, wide, height, i == 0 ? MenuCommand.ToTitle : MenuCommand.AskLevel);
            if (isLit)
            {
                Canvas.Box(x, y, wide, height, Vector4.One.Faded(0.1f));
                Canvas.Box(x, y, wide, height, Palette.Amber, border: 1f);
            }

            Canvas.TextIn(x + 10f, y, height, TextStyle.Label, names[i], i == at ? Palette.Amber : i < at ? Palette.Pale : Palette.Dim);
            x += wide;
        }
    }

    public void Panel(float x, float y, float width, float height) => Canvas.Stretched(Icon.Frame, FrameCorner, x, y, width, height, Vector4.One);

    /// <summary>A heading with an amber line under its beginning.</summary>
    /// <returns>Where the next thing goes.</returns>
    public float Section(float x, float y, float width, string title)
    {
        Canvas.Text(x, y, TextStyle.Strong, title, Palette.White, spacing: 2.25f);
        y += Canvas.LineHeight(TextStyle.Strong) + 6f;
        Canvas.Box(x, y, width, 1.5f, Vector4.One.Faded(0.18f));
        Canvas.Box(x, y, 72f, 2.5f, Palette.Amber);
        return y + 18f;
    }

    /// <summary>A large slanted plate with an icon and a label, and a line of explanation if there is one.</summary>
    public void Item(float x, float y, Icon icon, string label, MenuCommand command, int number = 0, string note = "", float width = 0f, float height = 0f,
        string tag = "", bool isNow = false)
    {
        bool isTall = note.Length > 0;
        width = width > 0f ? width : isTall ? NotedItemWidth : ItemWidth;
        height = height > 0f ? height : isTall ? NotedItemHeight : ItemHeight;
        bool isLit = Add(x, y, width, height, command, number);
        y += isLit && IsPressed ? PressDepth : 0f;
        Plate(Icon.PlateOff, x, y, width, height);
        if (isNow)
        {
            Canvas.Box(x + 5f, y + 1f, width - 6f, height - 14f, Palette.Amber.Faded(0.14f));
        }

        // The light runs in from the left, and the label makes way for it.
        float light = Light;
        if (light > 0f)
        {
            Plate(Icon.PlateOn, x, y, MathF.Max(2f * PlateCorner, width * light), height, isLit && IsPressed);
        }

        float right = x + width - 24f;
        x += LabelStep * light;
        Vector4 ink = Vector4.Lerp(isNow ? Palette.Amber : Palette.White, Palette.Ink, light);
        float size = isTall ? 36f : 28f;
        Canvas.Picture(icon, x + 24f, y + ((height - size) / 2f), size, ink);
        float left = x + 24f + size + 18f;
        if (!isTall)
        {
            Canvas.TextIn(left, y, height, TextStyle.Item, label, ink, spacing: 1.1f);
            return;
        }

        float lines = Canvas.LineHeight(TextStyle.Title) + Canvas.LineHeight(TextStyle.Body);
        float top = y + ((height - lines) / 2f);
        Canvas.Text(left, top, TextStyle.Title, label, ink, spacing: 1.1f);
        Canvas.TextIn(right, top, Canvas.LineHeight(TextStyle.Title), TextStyle.Button, tag, Vector4.Lerp(Palette.Amber, Palette.Ink, light), TextAlign.Right, 1.1f);
        Canvas.Text(left, top + Canvas.LineHeight(TextStyle.Title), TextStyle.Body, note, Vector4.Lerp(Palette.Pale, Palette.Ink, light), spacing: 0f);
    }

    /// <summary>Buttons side by side. The first is the main one.</summary>
    public void Buttons(float x, float y, params ReadOnlySpan<(string Label, MenuCommand Command)> list) => Buttons(x, y, 0, list);

    /// <summary>The same, with a number for whatever the main one chooses.</summary>
    public void Buttons(float x, float y, int number, params ReadOnlySpan<(string Label, MenuCommand Command)> list)
    {
        for (int i = 0; i < list.Length; i++)
        {
            x += Button(x, y, list[i].Label, list[i].Command, isMain: i == 0, number) + 12f;
        }
    }

    /// <summary>One button.</summary>
    /// <returns>Its width.</returns>
    public float Button(float x, float y, string label, MenuCommand command, bool isMain = false, int number = 0)
    {
        if (command == MenuCommand.None)
        {
            // Not yet: a bar that slows down towards its end, since nobody knows how long it takes.
            const float wide = 196f;
            _waits += _seconds;
            Canvas.TextIn(x + (wide / 2f), y - 5f, ButtonHeight, TextStyle.Button, label, Palette.Pale, TextAlign.Middle);
            Canvas.Box(x, y + ButtonHeight - 7f, wide, 5f, Vector4.One.Faded(0.16f));
            Canvas.Box(x, y + ButtonHeight - 7f, wide * (1f - MathF.Exp(-_waits / 1.6f)), 5f, Palette.Amber);
            return wide;
        }

        Icon? icon = label == "BACK" ? Icon.Back : label == "DEPLOY" ? Icon.Play : null;
        TextStyle style = isMain ? TextStyle.Strong : TextStyle.Button;
        float content = Canvas.Measure(style, label) + (icon is null ? 0f : 23f);
        float width = MathF.Max(isMain ? 196f : 142f, content + 48f);
        bool isLit = Add(x, y, width, ButtonHeight, command, number);
        y += isLit && IsPressed ? PressDepth : 0f;
        // Like the large plates: the light runs in from the left. The main one is amber anyway and turns paler.
        Plate(isMain ? Icon.PlateOn : Icon.PlateOff, x, y, width, ButtonHeight);
        float light = Light;
        if (light > 0f)
        {
            Plate(isMain ? Icon.PlateLit : Icon.PlateOn, x, y, MathF.Max(2f * PlateCorner, width * light), ButtonHeight, isLit && IsPressed);
        }

        Vector4 ink = isMain ? Palette.Ink : Vector4.Lerp(Palette.White, Palette.Ink, light);
        float left = x + ((width - content) / 2f);
        if (icon is Icon shape)
        {
            Canvas.Picture(shape, left, y + ((ButtonHeight - 15f) / 2f), 15f, ink);
            left += 23f;
        }

        Canvas.TextIn(left, y, ButtonHeight, style, label, ink);
        return width;
    }

    /// <summary>A row with a label and a few choices of which one is in force.</summary>
    public void Tabs(float x, float y, Icon icon, string label, ReadOnlySpan<string> names, int now, MenuCommand command)
    {
        RowHead(x, y, RowWidth, icon, label, isLit: false);
        const float height = 36f;
        const float gap = 6f;
        // All the room right of the label, however many there are.
        float left = x + TabsFrom;
        float width = (RowWidth - TabsFrom - 16f + gap) / names.Length - gap;
        for (int i = 0; i < names.Length; i++)
        {
            bool isLit = Add(left, y + 10f, width, height, command, i);
            if (i == now)
            {
                Plate(isLit ? Icon.PlateLit : Icon.PlateOn, left, y + 10f, width, height);
            }
            else
            {
                Canvas.Box(left, y + 10f, width, height, Vector4.One.Faded(0.07f));
                Canvas.Box(left, y + 10f, width, height, isLit ? Palette.Amber : Vector4.One.Faded(0.2f), border: 1f);
            }

            Canvas.TextIn(left + (width / 2f), y + 10f, height, TextStyle.Button, names[i],
                i == now ? Palette.Ink : isLit ? Palette.Amber : Palette.White, TextAlign.Middle, 1.1f);
            left += width + gap;
        }
    }

    /// <summary>A row with a label, a track with a knob, and the value in a box.</summary>
    public void Slider(float x, float y, Icon icon, string label, int dial, float share, string value)
    {
        bool isLit = Add(x, y, RowWidth, RowHeight, MenuCommand.Slide, dial);
        RowHead(x, y, RowWidth, icon, label, isLit);
        float from = x + TrackFrom;
        float length = RowWidth - TrackLess;
        float middle = y + (RowHeight / 2f);
        Canvas.Box(from, middle - 3.5f, length, 7f, Vector4.One.Faded(0.24f), cornerRadius: 3f);
        Canvas.Box(from, middle - 3.5f, MathF.Max(6f, length * share), 7f, Palette.Amber, cornerRadius: 3f);
        Canvas.Disc(new Vector2(from + (length * share), middle), 9f, Vector4.One);
        float box = x + RowWidth - 24f - 68f;
        Canvas.Box(box, middle - 16f, 68f, 32f, new Vector4(0.04f, 0.06f, 0.09f, 0.92f), cornerRadius: 3f);
        Canvas.Box(box, middle - 16f, 68f, 32f, Vector4.One.Faded(0.32f), cornerRadius: 3f, border: 1f);
        Canvas.TextIn(box + 34f, middle - 16f, 32f, TextStyle.Label, value, Palette.White, TextAlign.Middle, 0.4f);
    }

    /// <summary>What a key does: its caps on the left, the action on the right, over a hairline.</summary>
    public void Binding(float x, float y, float width, float height, string keys, string action)
    {
        float left = x;
        foreach (Range part in keys.AsSpan().Split(' '))
        {
            left += KeyCap(left, y + ((height - 24f) / 2f), 24f, keys.AsSpan()[part]) + 4f;
        }

        Canvas.Box(x + 126f, y + ((height - 14f) / 2f), 1f, 14f, Vector4.One.Faded(0.22f));
        Canvas.TextIn(x + 137f, y, height, TextStyle.Label, action, Palette.Pale, spacing: 0.9f);
        Canvas.Box(x, y + height - 1f, width, 1f, Vector4.One.Faded(0.1f));
    }

    /// <summary>How high <see cref="Pair"/> gets: a value too long for its row goes on in a second one.</summary>
    public float PairHeight(float width, float height, string label, string value) =>
        height + (FirstRow(width, label, value) < value.Length ? Canvas.LineHeight(TextStyle.Strong) : 0f);

    /// <summary>A label with its value at the far end, over a hairline.</summary>
    /// <returns>How high it is.</returns>
    public float Pair(float x, float y, float width, float height, string label, string value, Vector4 color)
    {
        int first = FirstRow(width, label, value);
        float all = PairHeight(width, height, label, value);
        Canvas.TextIn(x, y, height, TextStyle.Label, label, Palette.Pale, spacing: 1.1f);
        Canvas.TextIn(x + width, y, height, TextStyle.Strong, value.AsSpan(0, first), color, TextAlign.Right, 0.75f);
        if (first < value.Length)
        {
            Canvas.TextIn(x + width, y + all - height, height, TextStyle.Strong, value.AsSpan(first + 1), color, TextAlign.Right, 0.75f);
        }

        Canvas.Box(x, y + all - 1f, width, 1f, Vector4.One.Faded(0.12f));
        return all;
    }

    /// <summary>How many letters of a value fit beside its label, in whole words.</summary>
    private int FirstRow(float width, string label, string value)
    {
        return Fitting(TextStyle.Strong, value, 0.75f, width - Canvas.Measure(TextStyle.Label, label, 1.1f) - PairGap);
    }

    /// <summary>What the keys do, at the foot of every page.</summary>
    public void Hints(bool hasBack)
    {
        float x = Canvas.Width * 0.05f;
        float y = (Canvas.Height * 0.95f) - 26f;
        x += KeyCap(x, y, 26f, "ENTER") + 10f;
        x += Canvas.TextIn(x, y, 26f, TextStyle.Label, "SELECT", Palette.Dim, spacing: 1.1f) + 28f;
        if (hasBack)
        {
            x += KeyCap(x, y, 26f, "ESC") + 10f;
            Canvas.TextIn(x, y, 26f, TextStyle.Label, "BACK", Palette.Dim, spacing: 1.1f);
        }
    }

    /// <summary>Lines of running text.</summary>
    /// <returns>Where the next thing goes.</returns>
    public float Body(float x, float y, params ReadOnlySpan<string> lines)
    {
        foreach (string line in lines)
        {
            Canvas.Text(x, y, TextStyle.Body, line, Palette.Pale, spacing: 0f);
            y += Canvas.LineHeight(TextStyle.Body) * 1.1f;
        }

        return y;
    }

    private float KeyCap(float x, float y, float height, ReadOnlySpan<char> key)
    {
        float width = MathF.Max(26f, Canvas.Measure(TextStyle.Label, key, 0.4f) + 14f);
        Canvas.Box(x, y, width, height, new Vector4(0.05f, 0.08f, 0.11f, 0.92f), cornerRadius: 3f);
        Canvas.Box(x, y, width, height, Vector4.One.Faded(0.45f), cornerRadius: 3f, border: 1f);
        Canvas.TextIn(x + (width / 2f), y, height, TextStyle.Label, key, Palette.White, TextAlign.Middle, 0.4f);
        return width;
    }

    private void RowHead(float x, float y, float width, Icon icon, string label, bool isLit)
    {
        Canvas.Box(x, y, width, RowHeight, Vector4.One.Faded(isLit ? 0.11f : 0.055f));
        Canvas.Box(x, y, 3f, RowHeight, isLit ? Palette.Amber : Vector4.One.Faded(0.25f));
        Canvas.Picture(icon, x + 24f, y + 16f, 24f, isLit ? Palette.Amber : Palette.Pale);
        Canvas.TextIn(x + 62f, y, RowHeight, TextStyle.Button, label, isLit ? Palette.Amber : Palette.White, spacing: 1.1f);
    }

    private void Plate(Icon plate, float x, float y, float width, float height, bool isPressed = false)
    {
        float light = isPressed ? 0.78f : 1f;
        Canvas.Stretched(plate, PlateCorner, x, y, width, height, new Vector4(light, light, light, 1f));
    }

    /// <summary>Text that goes on in the next row where its room ends.</summary>
    /// <returns>Where the next thing goes.</returns>
    public float Paragraph(float x, float y, float width, ReadOnlySpan<char> words, Vector4 color)
    {
        while (words.Length > 0)
        {
            int count = Fitting(TextStyle.Body, words, 0f, width);
            Canvas.Text(x, y, TextStyle.Body, words[..count], color, spacing: 0f);
            y += Canvas.LineHeight(TextStyle.Body) * 1.1f;
            words = words[Math.Min(count + 1, words.Length)..];
        }

        return y;
    }

    /// <summary>How many letters fit into a width, in whole words.</summary>
    private int Fitting(TextStyle style, ReadOnlySpan<char> words, float spacing, float width)
    {
        int count = words.Length;
        while (Canvas.Measure(style, words[..count], spacing) > width && words[..count].LastIndexOf(' ') is int space and > 0)
        {
            count = space;
        }

        return count;
    }

    /// <summary>Makes a place that can be chosen, and says whether it is lit up.</summary>
    private bool Add(float x, float y, float width, float height, MenuCommand command, int number = 0)
    {
        _entries.Add(new Entry(new Vector2(x, y), new Vector2(x + width, y + height), command, number));
        bool isLit = Focus == _entries.Count - 1;
        if (_entries.Count <= _light.Length)
        {
            ref float light = ref _light[_entries.Count - 1];
            light = Math.Clamp(light + (isLit ? _seconds / LightsWithinSeconds : -_seconds / DimsWithinSeconds), 0f, 1f);
        }

        return isLit;
    }
}
