using System.Globalization;
using System.Numerics;
using Dustline.Game.Configuration;
using Dustline.Game.World;

namespace Dustline.Game.UI;

/// <summary>Which screen is up.</summary>
public enum GameScreen
{
    Title,
    Exit,
    /// <summary>All missions to choose from.</summary>
    Missions,
    Difficulty,
    /// <summary>The briefing of the raid.</summary>
    Orders,
    /// <summary>The briefing of the waves.</summary>
    Briefing,
    Settings,
    Playing,
    Paused,
    Restart,
    Quit,
    Result,
    /// <summary>How the story ends, after the last mission.</summary>
    Ending
}

/// <summary>The pages of the menus: what is on each and where. What a choice does is up to <see cref="GameUi"/>.</summary>
/// <remarks>Ported from <c>build_menu</c> in <c>GameInRust/native/src/menus.rs</c>, words included.</remarks>
internal sealed class GameMenu(OutpostSession first, PlayerSettings settings)
{
    /// <summary>What is loaded.</summary>
    public OutpostSession Session { get; set; } = first;

    /// <summary>The mission whose briefing is up. It may still be on its way.</summary>
    public RaidPlan Plan { get => _plan ?? Session.RaidPlan; set => _plan = value; }

    private RaidPlan? _plan;

    /// <summary>Whether nothing has been chosen yet.</summary>
    public bool IsFresh { get; set; } = true;

    /// <summary>Whether it can start.</summary>
    public bool IsReady { get; set; } = true;

    private static readonly RaidPlan[] Missions = [.. RaidPlan.Missions.Select(mission => RaidPlan.Load(OutpostAssets.Root, mission))];
    private static readonly string[] MissionNames = [.. Missions.Select((plan, i) => $"{i + 1:00}   {plan.Name}")];
    private static readonly Icon[] MissionIcons = [Icon.Compass, Icon.Target, Icon.Shield, Icon.Star, Icon.Compass];

    private const float ItemGap = 10f;
    private const float ColumnWidth = 282f;
    private const float BindingHeight = 28f;
    private const int BindingRows = 7;

    // Only what works in this version.
    private static readonly (string Keys, string Action)[] Controls =
    [
        ("W A S D", "MOVE"), ("SHIFT", "WALK"), ("C", "CROUCH"), ("W C", "SLIDE"), ("SPACE", "JUMP"),
        ("LMB", "FIRE"), ("RMB", "AIM"), ("R", "RELOAD"), ("1-6", "WEAPONS"), ("E", "USE"), ("G", "GRENADE"), ("F", "FLASHBANG"), ("M", "MAP"), ("ESC", "PAUSE")
    ];

    // The licence of these models asks for these lines.
    private static readonly string[] Credits =
    [
        "Models from sketchfab.com, CC BY 4.0, changed. Jeep: UAZ 001 by hawol.",
        "M4A1: AR-15 by IVA (dxmhl). Desert Eagle .50AE by drcrazzie.",
        "AKM by kennethtzh. MP5SD by ecler. M249 by Nortenko Dmytro.",
        "M1014 by drollShark. M110 by D_U. Tactical Knife by re1monsen.",
        "People: jeandiz (soldiers), Renderpeople (Eric, Carla, Claudia, Nathan, Sophia, Manuel)."
    ];

    private static readonly string[] LevelNames = [.. Difficulty.All.Select(level => level.Name.ToUpperInvariant())];

    /// <summary>The page as it was drawn last.</summary>
    public MenuPage Page { get; } = new();

    /// <summary>Which entry a page starts at.</summary>
    public int FirstFocus(GameScreen screen) => screen switch
    {
        // Nothing is lost by pressing Enter without looking.
        GameScreen.Restart or GameScreen.Quit => 1,
        // The step at the top of the page comes before the levels.
        GameScreen.Difficulty => 1 + settings.Level,
        GameScreen.Briefing => 2,
        _ => 0
    };

    public void Draw(Canvas canvas, GameScreen screen, float seconds)
    {
        Page.Begin(canvas, seconds);
        float left = canvas.Width * 0.05f;
        if (screen is not (GameScreen.Briefing or GameScreen.Orders))
        {
            // The first page of the menu lets the place breathe on the right. The others are dark all over.
            Shade(canvas, 0f, canvas.Height, 0f, canvas.Width, StopsOf(screen));
            canvas.Gradient(0f, canvas.Height * 0.64f, canvas.Width, canvas.Height * 0.36f, Palette.Night, 0f, 0.92f, falls: true);
        }

        switch (screen)
        {
            case GameScreen.Title:
                DrawTitle(canvas);
                break;
            case GameScreen.Exit:
                Page.Header("QUIT TO DESKTOP");
                Ask(left, "QUIT TO DESKTOP", "", ("QUIT", MenuCommand.Exit), ("CANCEL", MenuCommand.Cancel));
                break;
            case GameScreen.Restart:
                Page.Header("RESTART MISSION");
                Ask(left, "RESTART MISSION", "Progress in this run will be lost.", ("RESTART", MenuCommand.Deploy), ("CANCEL", MenuCommand.Cancel));
                break;
            case GameScreen.Quit:
                Page.Header("QUIT TO TITLE");
                Ask(left, "QUIT TO TITLE", "Progress in this run will be lost.", ("QUIT", MenuCommand.ToTitle), ("CANCEL", MenuCommand.Cancel));
                break;
            case GameScreen.Missions:
                DrawMissions(canvas, left);
                break;
            case GameScreen.Difficulty:
                DrawDifficulty(canvas, left);
                break;
            case GameScreen.Orders:
                DrawOrders(canvas, left);
                break;
            case GameScreen.Briefing:
                DrawBriefing(canvas, left);
                break;
            case GameScreen.Settings:
                DrawSettings(canvas, left);
                break;
            case GameScreen.Paused:
                DrawPause(canvas, left);
                break;
            case GameScreen.Result:
                DrawResult(canvas, left);
                break;
            case GameScreen.Ending:
                DrawEnding(canvas);
                break;
        }

        Page.Hints(hasBack: screen is not (GameScreen.Result or GameScreen.Ending));
    }

    // Opacity of the dark at 0, 18, 32, 46, 62 and 80 percent of the width.
    private static ReadOnlySpan<float> StopsOf(GameScreen screen) => screen switch
    {
        GameScreen.Title => [0.95f, 0.90f, 0.76f, 0.48f, 0.18f, 0f],
        GameScreen.Difficulty or GameScreen.Missions or GameScreen.Briefing => [0.88f, 0.82f, 0.74f, 0.66f, 0.62f, 0.60f],
        _ => [0.92f, 0.86f, 0.76f, 0.62f, 0.45f, 0.28f]
    };

    /// <summary>Darkens a strip of the screen between two edges, in even steps from left to right.</summary>
    private static void Shade(Canvas canvas, float top, float bottom, float from, float to, ReadOnlySpan<float> stops)
    {
        ReadOnlySpan<float> places = [0f, 0.18f, 0.32f, 0.46f, 0.62f, 0.80f, 1f];
        for (int i = 0; i < stops.Length; i++)
        {
            float start = places[i] * canvas.Width;
            float end = places[i + 1] * canvas.Width;
            float next = i + 1 < stops.Length ? stops[i + 1] : stops[i];
            float low = Math.Clamp(from, start, end);
            float high = Math.Clamp(to, start, end);
            if (high > low)
            {
                float Opacity(float x, float a, float b) => float.Lerp(a, b, (x - start) / (end - start));
                canvas.Gradient(low, top, high - low, bottom - top, Palette.Night, Opacity(low, stops[i], next), Opacity(high, stops[i], next));
            }
        }
    }

    private void DrawTitle(Canvas canvas)
    {
        float left = canvas.Width * 0.084f;
        (Icon Icon, string Label, MenuCommand Command)[] rows =
        [
            (Icon.Compass, "MISSIONS", MenuCommand.Missions), (Icon.Target, "WAVE MODE", MenuCommand.Waves),
            (Icon.Star, "TRAINING", MenuCommand.Training), (Icon.Gear, "SETTINGS", MenuCommand.Settings), (Icon.Exit, "QUIT TO DESKTOP", MenuCommand.AskExit)
        ];
        float height = 169f + (rows.Length * (MenuPage.ItemHeight + ItemGap)) - ItemGap;
        float y = Page.Brand(left, (canvas.Height - height) / 2f);
        foreach ((Icon icon, string label, MenuCommand command) in rows)
        {
            Page.Item(left, y, icon, label, command);
            y += MenuPage.ItemHeight + ItemGap;
        }
    }

    private void DrawMissions(Canvas canvas, float left)
    {
        Page.Header("MISSIONS");
        const float rows = MenuPage.NotedItemHeight + ItemGap - 14f;
        float height = 44f + (Missions.Length * rows) - ItemGap;
        float y = (canvas.Height - height - 58f) / 2f;
        Page.Panel(left, y, MenuPage.NotedItemWidth + 44f, height);
        for (int i = 0; i < Missions.Length; i++)
        {
            Page.Item(left + 22f, y + 22f + (i * rows), MissionIcons[i], MissionNames[i], MenuCommand.Raid, i, Missions[i].Line, height: MenuPage.NotedItemHeight - 14f);
        }

        Page.Button(left, y + height + 14f, "BACK", MenuCommand.ToTitle);
    }

    /// <summary>A question in a panel, with its answers.</summary>
    private void Ask(float left, string heading, string line, params ReadOnlySpan<(string Label, MenuCommand Command)> answers)
    {
        Canvas canvas = Page.Canvas;
        float height = 24f + canvas.LineHeight(TextStyle.Large) + 12f + (line.Length > 0 ? 46f : 0f) + MenuPage.ButtonHeight + 28f;
        float y = (canvas.Height - height) / 2f;
        Page.Panel(left, y, MathF.Max(460f, canvas.Measure(TextStyle.Large, heading) + (2f * MenuPage.PanelPad)), height);
        float x = left + MenuPage.PanelPad;
        y += 24f;
        canvas.Text(x, y, TextStyle.Large, heading, Palette.White, spacing: 0.75f);
        y += canvas.LineHeight(TextStyle.Large) + 12f;
        if (line.Length > 0)
        {
            Page.Body(x, y, line);
            y += 46f;
        }

        Page.Buttons(x, y, answers);
    }

    private void DrawDifficulty(Canvas canvas, float left)
    {
        Page.Header("DIFFICULTY");
        Page.Steps(1, ["1  WAVE MODE", "2  DIFFICULTY", "3  MISSION"]);
        const float rows = MenuPage.NotedItemHeight + ItemGap;
        float height = 44f + (Difficulty.All.Count * rows) - ItemGap;
        float width = MenuPage.NotedItemWidth + 44f;
        float y = (canvas.Height - height - 58f) / 2f;
        Page.Panel(left, y, width, height);
        ReadOnlySpan<Icon> icons = [Icon.Shield, Icon.Star, Icon.Target, Icon.Compass];
        for (int i = 0; i < Difficulty.All.Count; i++)
        {
            Difficulty level = Difficulty.All[i];
            Page.Item(left + 22f, y + 22f + (i * rows), icons[i], LevelNames[i], MenuCommand.Level, i, $"{level.Note}  {level.Waves} waves.");
        }

        Page.Button(left, y + height + 14f, "BACK", MenuCommand.ToTitle);
    }

    private void DrawBriefing(Canvas canvas, float left)
    {
        DrawPlan(canvas, left, ["1  WAVE MODE", $"2  {LevelNames[settings.Level]}", "3  MISSION"], "OPERATION  /  LAST STAND", BriefOf(settings.Difficulty.Waves), "LAST STAND", $"{settings.Difficulty.Waves} WAVES",
            ("LOCATION", "Outpost 07", Palette.White), ("WAVES", settings.Difficulty.Waves.ToString(CultureInfo.InvariantCulture), Palette.White),
            ("DIFFICULTY", settings.Difficulty.Name, Palette.Amber));
    }

    private void DrawOrders(Canvas canvas, float left)
    {
        RaidPlan plan = Plan;
        DrawPlan(canvas, left, [], "OPERATION SILENT HORIZON", plan.Briefing, plan.Name, plan.Line,
            ("LOCATION", plan.Location, Palette.White), ("ENVIRONMENT", plan.Environment, Palette.White), ("DIFFICULTY", settings.Difficulty.Name, Palette.Amber));
    }

    /// <summary>How wide the words of a briefing may be.</summary>
    internal const float PlanWidth = 452f;

    /// <summary>What a briefing says on the left, and the place itself in a frame on the right.</summary>
    private void DrawPlan(Canvas canvas, float left, string[] steps, string operation, string[] brief, string name, string line,
        params ReadOnlySpan<(string Label, string Value, Vector4 Color)> facts)
    {
        const float inner = PlanWidth;
        const float pair = 32f;
        float body = brief.Length * canvas.LineHeight(TextStyle.Body) * 1.1f;
        float height = 28f + canvas.LineHeight(TextStyle.Strong) + 24f + body + 10f + 24f + MenuPage.ButtonHeight + 28f;
        foreach ((string label, string value, _) in facts)
        {
            height += Page.PairHeight(inner, pair, label, value);
        }

        float pictureHeight = canvas.Height * 0.56f;
        float y = (canvas.Height - pictureHeight) / 2f;
        float frame = left + inner + (2f * MenuPage.PanelPad) + 28f;
        float right = canvas.Width * 0.95f;

        // Dark all over but for the frame, so that the place in it is the one bright thing.
        ReadOnlySpan<float> stops = StopsOf(GameScreen.Briefing);
        Shade(canvas, 0f, y + 4f, 0f, canvas.Width, stops);
        Shade(canvas, y + pictureHeight - 4f, canvas.Height, 0f, canvas.Width, stops);
        Shade(canvas, y + 4f, y + pictureHeight - 4f, 0f, frame + 4f, stops);
        Shade(canvas, y + 4f, y + pictureHeight - 4f, right - 4f, canvas.Width, stops);
        canvas.Gradient(frame + 4f, y + (pictureHeight * 0.6f), right - frame - 8f, (pictureHeight * 0.4f) - 4f, Palette.Night, 0f, 0.92f, falls: true);
        canvas.Stretched(Icon.OpenFrame, 48f, frame, y, right - frame, pictureHeight, Vector4.One);
        float foot = y + pictureHeight - 16f - canvas.LineHeight(TextStyle.Body);
        canvas.Text(frame + 26f, foot, TextStyle.Body, line, Palette.Pale, spacing: 0f);
        foot -= canvas.LineHeight(TextStyle.Large);
        canvas.Text(frame + 26f, foot, TextStyle.Large, name, Palette.White, spacing: 0.75f);
        canvas.Text(frame + 26f, foot - canvas.LineHeight(TextStyle.Label), TextStyle.Label, "OPERATION", Palette.Amber, spacing: 2.25f);

        Page.Header("BRIEFING");
        if (steps.Length > 0)
        {
            Page.Steps(2, steps);
        }

        Page.Panel(left, y, inner + (2f * MenuPage.PanelPad), height);
        float x = left + MenuPage.PanelPad;
        float at = Page.Section(x, y + 28f, inner, operation);
        at = Page.Body(x, at, brief) + 10f;
        foreach ((string label, string value, Vector4 color) in facts)
        {
            at += Page.Pair(x, at, inner, pair, label, value, color);
        }

        Page.Buttons(x, at + 24f, (IsReady ? "DEPLOY" : "LOADING", IsReady ? MenuCommand.Deploy : MenuCommand.None), ("BACK", MenuCommand.ToTitle));
    }

    private static string[] BriefOf(int waves) =>
    [
        $"Defend the airfield checkpoint against {(waves switch { 3 => "three", 7 => "seven", int.MaxValue => "endless", _ => "five" })} enemy waves.",
        "Use cover to recover health between firefights."
    ];

    private void DrawSettings(Canvas canvas, float left)
    {
        Page.Header("SETTINGS");
        const float row = MenuPage.RowHeight + ItemGap;
        const float width = MenuPage.RowWidth + (2f * MenuPage.PanelPad);
        float head = canvas.LineHeight(TextStyle.Button) + ItemGap;
        float height = 52f + (3f * head) + (4f * row) + 20f - ItemGap;
        float y = (canvas.Height - height - 76f) / 2f;
        Page.Panel(left, y, width, height);
        float x = left + MenuPage.PanelPad;
        float at = y + 26f;
        void Head(string words)
        {
            canvas.Text(x, at, TextStyle.Button, words, Palette.White, spacing: 2.25f);
            at += head;
        }

        void Slider(Icon icon, string label, Dial dial)
        {
            Page.Slider(x, at, icon, label, (int)dial, settings.ShareOf(dial), WordsOf(dial));
            at += row;
        }

        Head("GRAPHICS");
        Slider(Icon.Eye, "FIELD OF VIEW", Dial.View);
        at += 10f;
        Head("AUDIO");
        Slider(Icon.Speaker, "VOLUME", Dial.Volume);
        Slider(Icon.Music, "MUSIC", Dial.Music);
        at += 10f;
        Head("GAMEPLAY");
        Page.Tabs(x, at, Icon.Shield, "DIFFICULTY", LevelNames, settings.Level, MenuCommand.SetLevel);

        float second = left + width + 28f;
        Page.Panel(second, y, width, height);
        x = second + MenuPage.PanelPad;
        at = Page.Section(x, y + 26f, MenuPage.RowWidth, "CONTROLS");
        Slider(Icon.Mouse, "MOUSE SENSITIVITY", Dial.Mouse);
        DrawControls(x, at + 4f, columns: 1);

        float foot = y + height + 16f;
        Page.Button(left, foot, "BACK", MenuCommand.Cancel);
        foreach (string line in Credits)
        {
            canvas.Text(left + 166f, foot - 6f, TextStyle.Credit, line, Palette.Dim, spacing: 0f);
            foot += 15f;
        }
    }

    private void DrawControls(float x, float y, int columns)
    {
        int rows = (Controls.Length + columns - 1) / columns;
        float width = columns == 1 ? MenuPage.RowWidth : ColumnWidth;
        for (int i = 0; i < Controls.Length; i++)
        {
            Page.Binding(x + (i / rows * (ColumnWidth + 24f)), y + (i % rows * BindingHeight), width, BindingHeight,
                Controls[i].Keys, Controls[i].Action);
        }
    }

    private void DrawPause(Canvas canvas, float left)
    {
        Page.Header("PAUSED");
        string[] body = Session.Waves is WaveMode waves ? BriefOf(waves.Waves) : [Session.RaidPlan.Line];
        (Icon Icon, string Label, MenuCommand Command)[] rows =
        [
            (Icon.Play, "RESUME", MenuCommand.Resume), (Icon.Restart, "RESTART", MenuCommand.AskRestart),
            (Icon.Gear, "SETTINGS", MenuCommand.Settings), (Icon.Exit, "QUIT TO TITLE", MenuCommand.AskQuit)
        ];
        float inner = MathF.Max(MenuPage.ItemWidth, body.Max(line => canvas.Measure(TextStyle.Body, line, 0f)));
        float height = 26f + canvas.LineHeight(TextStyle.Strong) + 24f + (body.Length * canvas.LineHeight(TextStyle.Body) * 1.1f) + 12f
            + (rows.Length * (MenuPage.ItemHeight + ItemGap)) - ItemGap + 26f;
        float y = (canvas.Height - height) / 2f;
        Page.Panel(left, y, inner + (2f * MenuPage.PanelPad), height);
        float x = left + MenuPage.PanelPad;
        float at = Page.Section(x, y + 26f, inner, "MISSION PAUSED");
        at = Page.Body(x, at, body) + 12f;
        foreach ((Icon icon, string label, MenuCommand command) in rows)
        {
            Page.Item(x, at, icon, label, command, width: inner);
            at += MenuPage.ItemHeight + ItemGap;
        }

        const float width = MenuPage.RowWidth + (2f * MenuPage.PanelPad);
        float controls = 26f + canvas.LineHeight(TextStyle.Strong) + 24f + (BindingRows * BindingHeight) + 26f;
        float right = (canvas.Width * 0.95f) - width;
        float middle = (canvas.Height - controls) / 2f;
        Page.Panel(right, middle, width, controls);
        DrawControls(right + MenuPage.PanelPad, Page.Section(right + MenuPage.PanelPad, middle + 26f, MenuPage.RowWidth, "CONTROLS"), columns: 2);
    }

    /// <summary>Seconds the ending has been up.</summary>
    public float EndingSeconds { get; set; }

    // The photograph from the case shows Kestrel's former squad, and on its back stands: ASK HALE.
    private static readonly string[] EndingLines =
    [
        "Adrian laid the photograph on the table.", "He asked Hale only one question.", "", "\"How long have you known?\"", "",
        "Hale did not look up.", "\"Since before the aircraft left the ground.\"", "",
        "By morning, Operation Silent Horizon had been erased from every record.", "So had the name Kestrel."
    ];

    /// <summary>The last page of the story: line after line out of the dark, then what comes after it.</summary>
    private void DrawEnding(Canvas canvas)
    {
        canvas.Box(0f, 0f, canvas.Width, canvas.Height, new Vector4(0f, 0f, 0f, 1f));
        float row = canvas.LineHeight(TextStyle.Body) * 1.35f;
        float middle = canvas.Width / 2f;
        float y = canvas.Height * 0.17f;
        for (int i = 0; i < EndingLines.Length; i++)
        {
            float shown = Math.Clamp((EndingSeconds - 0.8f - (i * 1.15f)) / 0.9f, 0f, 1f);
            canvas.Text(middle, y, TextStyle.Body, EndingLines[i], (EndingLines[i].StartsWith('"') ? Palette.Gold : Palette.White).Faded(shown), TextAlign.Middle, 0f);
            y += row;
        }

        float after = Math.Clamp((EndingSeconds - 1.6f - (EndingLines.Length * 1.15f)) / 0.9f, 0f, 1f);
        y += row;
        canvas.Text(middle, y, TextStyle.Large, "THE STORY ENDS HERE", Palette.White.Faded(after), TextAlign.Middle, 3f);
        y += canvas.LineHeight(TextStyle.Large) + 12f;
        canvas.Text(middle, y, TextStyle.Small, "Dustline is a pre-release. There are five missions and no more.", Palette.Pale.Faded(after), TextAlign.Middle, 0f);
        y += row;
        canvas.Text(middle, y, TextStyle.Small, "Wave Mode has no end. See how long you last.", Palette.Pale.Faded(after), TextAlign.Middle, 0f);
        Page.Buttons(middle - 196f, y + (row * 1.6f), ("WAVE MODE", MenuCommand.Waves), ("QUIT TO TITLE", MenuCommand.ToTitle));
    }

    private void DrawResult(Canvas canvas, float left)
    {
        bool isWon = Session.Outcome == true;
        Page.Header(isWon ? "MISSION COMPLETE" : "MISSION FAILED");
        int kills = Session.Combat!.Kills;
        string time = ClockOf(Session.PlayedSeconds);
        const float inner = 420f;
        const float pair = 38f;
        (string Label, string Value)[] rows =
        [
            ("TIME", time), ("KILLS", kills.ToString(CultureInfo.InvariantCulture)),
            ("ACCURACY", $"{(Session.Combat.ShotsFired == 0 ? 0 : Session.Combat.ShotsHit * 100 / Session.Combat.ShotsFired)}%")
        ];
        if (Session.Raid is RaidMode raid)
        {
            rows = [.. rows, ("OBJECTIVES", $"{raid.StepNumber} / {raid.StepCount}")];
        }

        if (Session.Waves is not null)
        {
            rows = [.. rows, ("BEST WAVE", settings.BestWave.ToString(CultureInfo.InvariantCulture))];
        }

        string[] outcome = isWon && Session.Raid is not null ? Session.RaidPlan.Outcome : [];
        float story = outcome.Length == 0 ? 0f : 14f + (outcome.Length * canvas.LineHeight(TextStyle.Body) * 1.1f);
        string tag = Session.Waves is null ? isWon ? "MISSION COMPLETE" : "MISSION FAILED" : isWon ? "OUTPOST SECURED" : "OUTPOST LOST";
        string line = Session.Waves is WaveMode waves ? waves.IsEndless ? $"Wave {waves.Wave}  •  {kills} eliminations" : $"Wave {waves.Wave} / {waves.Waves}  •  {kills} eliminations" : Session.RaidPlan.Name;
        float height = 24f + canvas.LineHeight(TextStyle.Button) + 8f + canvas.LineHeight(TextStyle.Title) + 14f + (rows.Length * pair) + story + 24f + MenuPage.ButtonHeight + 28f;
        float y = (canvas.Height - height) / 2f;
        Page.Panel(left, y, inner + (2f * MenuPage.PanelPad), height);
        float x = left + MenuPage.PanelPad;
        float at = y + 24f;
        canvas.Text(x, at, TextStyle.Button, tag, isWon ? Palette.Amber : Palette.Tomato, spacing: 2.25f);
        at += canvas.LineHeight(TextStyle.Button) + 8f;
        canvas.Text(x, at, TextStyle.Title, line, Palette.White, spacing: 0.75f);
        at += canvas.LineHeight(TextStyle.Title) + 14f;
        foreach ((string label, string value) in rows)
        {
            Page.Pair(x, at, inner, pair, label, value, Palette.White);
            at += pair;
        }

        if (outcome.Length > 0)
        {
            at = Page.Body(x, at + 14f, outcome);
        }

        if (isWon && Session.Raid is not null && Session.Level.Name == RaidPlan.Missions[^1])
        {
            Page.Buttons(x, at + 24f, ("CONTINUE", MenuCommand.Ending), ("QUIT TO TITLE", MenuCommand.ToTitle));
            return;
        }

        int next = Array.IndexOf(RaidPlan.Missions, Session.Level.Name) + 1;
        if (isWon && Session.Raid is not null && next < RaidPlan.Missions.Length)
        {
            Page.Buttons(x, at + 24f, next, ("NEXT MISSION", MenuCommand.Raid), ("QUIT TO TITLE", MenuCommand.ToTitle));
            return;
        }

        Page.Buttons(x, at + 24f, (Session.Waves is null ? "RESTART MISSION" : "PLAY AGAIN", MenuCommand.Deploy), ("QUIT TO TITLE", MenuCommand.ToTitle));
    }

    private string WordsOf(Dial dial) => dial switch
    {
        Dial.View => string.Create(CultureInfo.InvariantCulture, $"{settings.View:0}°"),
        Dial.Volume => string.Create(CultureInfo.InvariantCulture, $"{settings.Volume:0}%"),
        Dial.Music => string.Create(CultureInfo.InvariantCulture, $"{settings.Music:0}%"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{settings.Mouse:0.00}×")
    };

    private static string ClockOf(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";
}
