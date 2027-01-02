using System.Numerics;
using System.Reflection;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Game.Characters.Player;
using Dustline.Game.Combat;
using Dustline.Game.Configuration;
using Dustline.Game.Platform;
using Dustline.Game.UI;
using Dustline.Game.Weapons;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

internal static class HudTests
{
    private const float Step = 1f / 60f;

    public static void Register(TestRunner runner)
    {
        runner.Run("Missions: five to choose from, each starts once it is loaded, and M opens the map in play", MissionsAreChosen);
        runner.Run("Menu: what is pointed at lights up from the left, gives under the button, and every action has a sound", MenuAnswers);
        runner.Run("HUD: the menus lead where they say, by keyboard and by mouse", MenusLeadSomewhere);
        runner.Run("Settings: sliders work with the mouse and the keys, reach the game at once and are kept in the file", SettingsLast);
        runner.Run("Missions: no words on a briefing run over others or out of their panel, on any screen", BriefingsAreReadable);
        runner.Run("Menus: on every page the words stay on their plates and in their panels", SettingsAreReadable);
        runner.Run("Loading screen: the bar shows how far it is, and the screen goes when all is done", SplashFills);
        runner.Run("HUD: everything stays inside the picture on narrow, usual and wide screens", FitsEveryScreen);
        runner.Run("HUD: a guard counts as seen in view, not behind the player or a wall, and is forgotten on restart", SeesOnlyWhatIsInView);
        runner.Run("HUD: an arc points at whoever is about to notice the player, and goes once the fight begins", ArcPointsAtWatcher);
        runner.Run("HUD: the body and every gun have an outline of their own, drawn from the game's models", OutlinesComeFromModels);
        runner.Run("HUD: the figure empties with the wounds and kneels with the player", FigureShowsHealthAndStance);
        runner.Run("HUD: the held gun is shown, and the carried ones for a moment after a change", ShowsHeldAndCarriedGuns);
        runner.Run("HUD: drawing it allocates nothing", AllocatesNothing);
        runner.Run("HUD: the window hands keys, mouse and focus to the menus, and the game stands still behind them", WindowObeysMenus);
        runner.Run("Mouse: a raw packet gives the hand's own movement, and other devices and absolute places give none", RawMouseReadsMovement);
    }

    internal static readonly Lazy<UiSheet> Sheet = new(() => UiSheet.Draw(OutpostAssets.Root, Canvas.ScaleFor(1080)));

    // The whole game as it starts: every soldier, every gun, and the sheet with their outlines.
    private static readonly Lazy<(OutpostSession Session, UiSheet Sheet)> Game = new(() =>
    {
        OutpostCharacters characters = OutpostCharacters.Load(OutpostAssets.Root);
        PlayerCombat combat = PlayerCombat.LoadRack(OutpostAssets.Root, characters.Models, new ShotTargets(characters.Soldiers));
        float scale = Canvas.ScaleFor(1080);
        return (new OutpostSession(OutpostAssets.LoadLevel(), soldiers: characters.Soldiers, combat: combat),
            UiSheet.Draw(OutpostAssets.Root, scale, Silhouettes.DrawAll(characters, combat, scale)));
    });

    private static OverlayQuad[] PicturesOf(GameUi ui, UiSheet sheet, int outline) =>
        [.. ui.BuildFrame(1920, 1080).Overlay.Where(quad => quad.Kind == OverlayKind.Picture
            && quad.Picture.X == sheet.Outline(outline).Place.X && quad.Picture.Z == sheet.Outline(outline).Place.Z
            && quad.Picture.Y >= sheet.Outline(outline).Place.Y && quad.Picture.W <= sheet.Outline(outline).Place.W)];

    private static void BriefingsAreReadable()
    {
        (OutpostSession session, UiSheet sheet) = Game.Value;
        foreach ((int width, int height) in new[] { (1280, 720), (1280, 1024), (1920, 1080), (3840, 2160) })
        {
            for (int number = 0; number < RaidPlan.Missions.Length; number++)
            {
                var ui = new GameUi(session, sheet, new PlayerSettings());
                Pick(ui, MenuCommand.Missions);
                ui.BuildFrame(width, height);
                while (ui.Page.Entries[ui.Page.Focus].Command != MenuCommand.Raid || ui.Page.Entries[ui.Page.Focus].Number != number)
                {
                    ui.Move(1);
                }

                ui.Choose();
                OverlayQuad[] letters = [.. ui.BuildFrame(width, height).Overlay.Where(quad => quad.Kind == OverlayKind.Glyph)];
                for (int i = 0; i < letters.Length; i++)
                {
                    // The next letter of a word may touch: every one has a margin.
                    for (int k = i + 2; k < letters.Length; k++)
                    {
                        // How much of the smaller letter lies under the other, from side to side and from top to bottom.
                        Vector2 shared = letters[i].Half + letters[k].Half - Vector2.Abs(letters[i].Middle - letters[k].Middle);
                        Vector2 small = Vector2.Min(letters[i].Half, letters[k].Half) * 2f;
                        TestRunner.AssertTrue(shared.X < small.X * 0.5f || shared.Y < small.Y * 0.5f,
                            $"{RaidPlan.Missions[number]} at {width}x{height}: letters lie on each other at {letters[i].Middle}.");
                    }
                }

                foreach (string line in RaidPlan.Load(OutpostAssets.Root, RaidPlan.Missions[number]).Briefing)
                {
                    TestRunner.AssertTrue(ui.Page.Canvas.Measure(TextStyle.Body, line, 0f) <= GameMenu.PlanWidth, $"'{line}' is wider than its panel.");
                }
            }
        }
    }

    private static void SettingsAreReadable()
    {
        (OutpostSession session, UiSheet sheet) = Game.Value;
        foreach ((int width, int height) in new[] { (1280, 720), (1280, 1024), (1920, 1080), (3840, 2160) })
        {
            var ui = new GameUi(session, sheet, new PlayerSettings());
            Pick(ui, MenuCommand.Settings);
            for (int page = 0; page < 5; page++)
            {
                while (ui.Page.Entries[ui.Page.Focus] is not { Command: MenuCommand.SettingsPage } entry || entry.Number != page)
                {
                    ui.Move(1);
                }

                ui.Choose();
                OverlayQuad[] quads = [.. ui.BuildFrame(width, height).Overlay];
                OverlayQuad[] letters = [.. quads.Where(quad => quad.Kind == OverlayKind.Glyph)];
                MenuPage.Entry[] entries = [.. ui.Page.Entries];
                // The page keeps its places in canvas units, the picture has them in pixels.
                float scale = ui.Page.Canvas.Scale;
                float panel = entries.Where(entry => entry.Command == MenuCommand.SettingsPage).Max(entry => entry.High.X) * scale;
                OverlayQuad[] frame = [.. quads.Where(quad => quad.Kind == OverlayKind.Picture && quad.Middle.X > panel)];
                Vector2 end = new(frame.Max(quad => quad.Middle.X + quad.Half.X), frame.Max(quad => quad.Middle.Y + quad.Half.Y));
                OverlayQuad[] inside = [.. letters.Where(letter => letter.Middle.X > panel && letter.Middle.Y > frame.Min(quad => quad.Middle.Y - quad.Half.Y))];
                TestRunner.AssertTrue(inside.Length > 20 && inside.All(letter => letter.Middle.X + letter.Half.X < end.X && letter.Middle.Y + letter.Half.Y < end.Y),
                    $"Page {page} at {width}x{height}: words run out of their panel.");
                int onLevels = letters.Count(letter => entries.Any(entry => entry.Command == MenuCommand.SetLevel && entry.Holds(letter.Middle / scale)));
                TestRunner.AssertTrue(onLevels == (page == 3 ? Difficulty.All.Sum(level => level.Name.Length) : 0), $"{width}x{height}: {onLevels} letters lie on the levels.");
            }

            foreach (MenuCommand list in new[] { MenuCommand.Waves, MenuCommand.Missions })
            {
                ui = new GameUi(session, sheet, new PlayerSettings());
                Pick(ui, list);
                OverlayQuad[] letters = [.. ui.BuildFrame(width, height).Overlay.Where(quad => quad.Kind == OverlayKind.Glyph)];
                float scale = ui.Page.Canvas.Scale;
                foreach (MenuPage.Entry entry in ui.Page.Entries.Where(entry => entry.Command is MenuCommand.Level or MenuCommand.Raid))
                {
                    TestRunner.AssertTrue(letters.Where(letter => letter.Middle.Y > entry.Low.Y * scale && letter.Middle.Y < entry.High.Y * scale).All(letter => letter.Middle.X + letter.Half.X < entry.High.X * scale),
                        $"{list} at {width}x{height}: the words of entry {entry.Number} run out of their plate.");
                }
            }
        }
    }

    private static void SplashFills()
    {
        static int Filled(float share)
        {
            using var art = new Splash.Art(OutpostAssets.Root, new Size(960, 540));
            using var picture = new Bitmap(960, 540);
            using (Graphics draw = Graphics.FromImage(picture))
            {
                art.Paint(draw, share, 1f);
            }

            return Enumerable.Range(0, 960).Count(x => picture.GetPixel(x, (int)(540 * 0.915f) + 4) is { R: > 240, G: > 150 and < 185, B: < 40 });
        }

        TestRunner.AssertTrue(Filled(0f) == 0 && Filled(0.5f) is > 150 and < 170 && Filled(1f) is > 305 and < 330, $"The bar shows its share, not {Filled(0.5f)} of 320 pixels at half.");
        // Beside the screen, so that nobody is disturbed.
        var splash = new Splash(new Rectangle(-32000, 0, 320, 180), hasMotion: true);
        splash.Reach(0.5f, 0.9f);
        splash.StayOnTop();
        splash.Dispose();
        TestRunner.AssertTrue(splash.IsGone, "It goes once everything is there.");
    }

    private static void MissionsAreChosen()
    {
        (OutpostSession session, UiSheet sheet) = Game.Value;
        var ui = new GameUi(session, sheet, new PlayerSettings());
        void To(MenuCommand command)
        {
            ui.BuildFrame(1920, 1080);
            for (int i = 0; i < 12 && ui.Current != command; i++)
            {
                ui.Move(1);
            }

            TestRunner.AssertTrue(ui.Current == command, $"{ui.Screen} has no {command}.");
        }

        To(MenuCommand.Missions);
        ui.Choose();
        To(MenuCommand.Raid);
        TestRunner.AssertTrue(ui.Page.Entries.Count(entry => entry.Command == MenuCommand.Raid) == 5, "Five missions to choose from.");
        ui.Move(2);
        ui.BuildFrame(1920, 1080);
        TestRunner.AssertTrue(ui.WantedMission == "Outpost07", "Passing over a mission does not load it.");
        Thread.Sleep(300);
        ui.BuildFrame(1920, 1080);
        TestRunner.AssertTrue(ui.WantedMission == "Quarry" && ui.Screen == GameScreen.Missions, "Whoever stays on one finds it loading already.");
        ui.Move(1);
        ui.Choose();
        ui.BuildFrame(1920, 1080);
        TestRunner.AssertTrue(ui.Screen == GameScreen.Orders && ui.WantedMission == "PumpStation" && ui.Page.Entries.All(entry => entry.Command != MenuCommand.Deploy),
            "The fourth is asked for, and cannot start before it is there.");
        ui.Back();
        TestRunner.AssertTrue(ui.Screen == GameScreen.Missions, "Back leads to the list.");
        To(MenuCommand.Raid);
        ui.Choose();
        To(MenuCommand.Deploy);
        TestRunner.AssertTrue(ui.WantedMission == "Outpost07", "The one that is loaded can start at once.");
        TestRunner.AssertTrue(!ui.IsMapOpen, "The map stays away from menus.");
        ui.Choose();
        ui.ToggleMap();
        TestRunner.AssertTrue(!ui.IsMapOpen || session.Scene is null, "No map during a film.");
        while (session.Scene is not null)
        {
            session.StepSimulation(MovementInputState.Zero with { AnyPressed = true }, Step);
        }

        ui.ToggleMap();
        TestRunner.AssertTrue(ui.IsMapOpen && ui.BuildFrame(1920, 1080).Camera.PitchRadians < -1.5f, "M looks down from above.");
        ui.Back();
        TestRunner.AssertTrue(!ui.IsMapOpen && ui.IsPlaying, "Escape puts the map away.");
    }

    private static void MenuAnswers()
    {
        (OutpostSession session, UiSheet sheet) = Game.Value;
        var ui = new GameUi(session, sheet, new PlayerSettings());
        void Show(int milliseconds)
        {
            ui.BuildFrame(1920, 1080);
            Thread.Sleep(milliseconds);
            ui.BuildFrame(1920, 1080);
        }

        float scale = Canvas.ScaleFor(1080);
        Point Middle(int entry)
        {
            Vector2 at = (ui.Page.Entries[entry].Low + ui.Page.Entries[entry].High) / 2f * scale;
            return new Point((int)at.X, (int)at.Y);
        }

        Show(60);
        Show(60);
        Show(60);
        TestRunner.AssertTrue(ui.Page.LightOf(0) == 1f && ui.TakeSound() is null, "The first entry is lit without a sound.");
        Point second = Middle(1);
        ui.Point(second.X, second.Y);
        TestRunner.AssertTrue(ui.TakeSound() == "menu_move", "Another entry clicks.");
        ui.Point(second.X + 3, second.Y);
        TestRunner.AssertTrue(ui.TakeSound() is null, "Moving about on it does not.");
        Show(30);
        float early = ui.Page.LightOf(1);
        TestRunner.AssertTrue(early is > 0f and < 1f && ui.Page.LightOf(0) is > 0f and < 1f, $"One light comes while the other goes: {early:F2}.");
        ui.Press(second.X, second.Y);
        TestRunner.AssertTrue(ui.Page.IsPressed, "The plate gives under the button.");
        ui.Release(second.X, second.Y);
        TestRunner.AssertTrue(!ui.Page.IsPressed && ui.TakeSound() == "menu_choose" && ui.Screen != GameScreen.Title, "Letting go chooses.");
        ui.BuildFrame(1920, 1080);
        ui.Back();
        TestRunner.AssertTrue(ui.TakeSound() == "menu_back" && ui.Screen == GameScreen.Title, "Back sounds different.");
        var still = new GameUi(session, sheet, new PlayerSettings()) { HasMotion = false };
        still.BuildFrame(1920, 1080);
        TestRunner.AssertTrue(still.Page.LightOf(0) == 1f, "Without motion the light is simply there.");
    }

    private static void OutlinesComeFromModels()
    {
        (OutpostSession session, UiSheet sheet) = Game.Value;
        TestRunner.AssertTrue(sheet.OutlineCount == Silhouettes.FirstGun + session.Combat!.GunCount, "Two stances and every gun need an outline.");
        float Shape(int outline) => sheet.Outline(outline).Size.X / sheet.Outline(outline).Size.Y;
        TestRunner.AssertTrue(Shape(Silhouettes.Standing) < 0.5f, $"A standing body is narrow, not {Shape(Silhouettes.Standing):F2}.");
        TestRunner.AssertTrue(sheet.Outline(Silhouettes.Kneeling).Size.Y < 0.85f * sheet.Outline(Silhouettes.Standing).Size.Y, "Whoever kneels is lower.");
        for (int i = 0; i < session.Combat.GunCount; i++)
        {
            WeaponDefinition gun = session.Combat.GunAt(i).Definition;
            float shape = Shape(Silhouettes.FirstGun + i);
            TestRunner.AssertTrue(gun.Feed == WeaponFeed.Pistol ? shape is > 1f and < 2.2f : shape is > 1.8f and < 6f, $"{gun.Label} has the shape {shape:F2}.");
        }
    }

    private static void FigureShowsHealthAndStance()
    {
        (OutpostSession session, UiSheet sheet) = Game.Value;
        var ui = new GameUi(session, sheet, new PlayerSettings());
        ui.Play();
        session.StartPatrols(Difficulty.Normal);
        void Run(MovementInputState input)
        {
            for (int i = 0; i < 40; i++)
            {
                session.StepSimulation(input, Step);
            }
        }

        Run(MovementInputState.Zero);
        TestRunner.AssertTrue(PicturesOf(ui, sheet, Silhouettes.Standing).Length == 1, "An unhurt body is one full figure.");
        session.Health.Hurt(60f, session.Squad!.PlayerEye + Vector3.UnitX);
        OverlayQuad[] parts = PicturesOf(ui, sheet, Silhouettes.Standing);
        TestRunner.AssertTrue(parts.Length == 2, "A hurt one is lost above and left below.");
        OverlayQuad lost = parts.MinBy(part => part.Middle.Y);
        OverlayQuad left = parts.MaxBy(part => part.Middle.Y);
        TestRunner.AssertNear(left.Half.Y / (left.Half.Y + lost.Half.Y), session.Health.Health / PlayerHealth.Full, 0.01f, "Part of the figure that is left");
        TestRunner.AssertTrue(lost.Color.W < 0.5f * left.Color.W, "What is lost has to be fainter.");
        Run(MovementInputState.Zero with { Crouch = true });
        TestRunner.AssertTrue(session.Player.IsCrouched && PicturesOf(ui, sheet, Silhouettes.Standing).Length == 0
            && PicturesOf(ui, sheet, Silhouettes.Kneeling).Length > 0, "The figure kneels with the player.");
    }

    private static void ShowsHeldAndCarriedGuns()
    {
        (OutpostSession session, UiSheet sheet) = Game.Value;
        var ui = new GameUi(session, sheet, new PlayerSettings());
        ui.Play();
        session.StartPatrols(Difficulty.Normal);
        PlayerCombat combat = session.Combat!;
        void Run(MovementInputState input, float seconds)
        {
            for (int i = 0; i < seconds / Step; i++)
            {
                session.StepSimulation(input, Step);
            }
        }

        int Shown(int gun) => PicturesOf(ui, sheet, Silhouettes.FirstGun + gun).Length;
        Run(MovementInputState.Zero, 1f);
        for (int i = 0; i < combat.GunCount; i++)
        {
            int expected = (combat.Owns(i) ? 1 : 0) + (i == 0 ? 1 : 0);
            TestRunner.AssertTrue(Shown(i) == expected, $"At the start gun {i} is shown {Shown(i)} times instead of {expected}.");
        }

        Run(MovementInputState.Zero, PlayerCombat.GunsShownSeconds);
        TestRunner.AssertTrue(Shown(0) == 1 && Shown(1) == 0, "After a moment only the held gun is left.");
        Run(MovementInputState.Zero with { WeaponNumber = 2 }, Step);
        Run(MovementInputState.Zero, 1f);
        TestRunner.AssertTrue(combat.Slot == 1 && Shown(1) == 2 && Shown(0) == 1, "A change shows the new gun and what else is carried.");
        Run(MovementInputState.Zero, PlayerCombat.GunsShownSeconds);
        TestRunner.AssertTrue(Shown(1) == 1 && Shown(0) == 0, "Then only the new gun is left.");
    }

    private static GameUi NewUi(out OutpostSession session, params AxisAlignedBox[] boxes) => NewUi(out session, new PlayerSettings(), null, boxes);

    private static GameUi NewUi(out OutpostSession session, PlayerSettings settings, string? path, params AxisAlignedBox[] boxes)
    {
        session = GuardTests.NewScene([new Vector2(0f, -30f), new Vector2(0f, 30f)], 180f, boxes);
        var ui = new GameUi(session, Sheet.Value, settings, path);
        ui.BuildFrame(1920, 1080);
        return ui;
    }

    // Goes to an entry with the arrow keys, as a player would, and chooses it.
    private static void Pick(GameUi ui, MenuCommand command)
    {
        ui.BuildFrame(1920, 1080);
        for (int i = 0; i < 12 && ui.Current != command; i++)
        {
            ui.Move(1);
        }

        TestRunner.AssertTrue(ui.Choose() == command, $"{ui.Screen} does not offer {command}.");
        ui.BuildFrame(1920, 1080);
    }

    private static void MenusLeadSomewhere()
    {
        var settings = new PlayerSettings();
        GameUi ui = NewUi(out OutpostSession session, settings, null);
        void At(GameScreen screen) => TestRunner.AssertTrue(ui.Screen == screen, $"Expected {screen}, got {ui.Screen}.");
        At(GameScreen.Title);
        ui.Pause();
        At(GameScreen.Title);
        TestRunner.AssertTrue(ui.HasMusic, "The title has its tune.");

        // The first time the difficulty is asked for, then remembered.
        Pick(ui, MenuCommand.Waves);
        At(GameScreen.Difficulty);
        Pick(ui, MenuCommand.Level);
        At(GameScreen.Briefing);
        ui.Back();
        At(GameScreen.Title);
        Pick(ui, MenuCommand.Waves);
        At(GameScreen.Difficulty);
        Pick(ui, MenuCommand.Level);
        At(GameScreen.Briefing);
        Pick(ui, MenuCommand.AskLevel);
        Pick(ui, MenuCommand.Level);
        TestRunner.AssertTrue(ui.Current == MenuCommand.Deploy, "The briefing starts at DEPLOY.");
        Pick(ui, MenuCommand.Deploy);
        TestRunner.AssertTrue(ui.IsPlaying && session.Waves is not null && !ui.HasMusic, "DEPLOY starts the waves.");
        TestRunner.AssertTrue(ui.Choose() == MenuCommand.None && ui.IsPlaying, "Nothing can be chosen while playing.");

        ui.Back();
        At(GameScreen.Paused);
        TestRunner.AssertTrue(!ui.HasMusic, "The pause is silent.");
        Pick(ui, MenuCommand.Settings);
        ui.Back();
        At(GameScreen.Paused);
        ui.BuildFrame(1920, 1080);
        Pick(ui, MenuCommand.AskRestart);
        TestRunner.AssertTrue(ui.Current == MenuCommand.Cancel, "Nothing may be lost by pressing Enter without looking.");
        Pick(ui, MenuCommand.Cancel);
        At(GameScreen.Paused);
        Pick(ui, MenuCommand.AskRestart);
        Pick(ui, MenuCommand.Deploy);
        TestRunner.AssertTrue(ui.IsPlaying && session.Waves!.Wave == 0, "A restart begins the waves again.");

        // A death leads to the result, and that back into the game or to the title.
        session.Health.Hurt(1000f, Vector3.One);
        for (int i = 0; i < 240; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        ui.BuildFrame(1920, 1080);
        At(GameScreen.Result);
        ui.Back();
        At(GameScreen.Result);
        ui.BuildFrame(1920, 1080);
        Pick(ui, MenuCommand.Deploy);
        TestRunner.AssertTrue(ui.IsPlaying && session.Health.IsAlive, "Playing again starts over.");
        ui.Back();
        Pick(ui, MenuCommand.AskQuit);
        Pick(ui, MenuCommand.ToTitle);
        At(GameScreen.Title);
        Pick(ui, MenuCommand.Missions);
        Pick(ui, MenuCommand.Raid);
        At(GameScreen.Orders);
        ui.Back();
        At(GameScreen.Missions);
        ui.Back();
        At(GameScreen.Title);
        Pick(ui, MenuCommand.Missions);
        Pick(ui, MenuCommand.Raid);
        TestRunner.AssertTrue(ui.Current == MenuCommand.Deploy && ui.HasMusic, "The briefing of the raid starts at DEPLOY.");
        Pick(ui, MenuCommand.Deploy);
        TestRunner.AssertTrue(ui.IsPlaying && session.Waves is null && session.Raid is not null, "OUTPOST 07 is a raid without waves.");
        for (int i = 0; i < 60; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        ui.Back();
        session.StepSimulation(MovementInputState.Zero, Step);
        TestRunner.AssertTrue(ui.IsPlaying && session.Scene is null, "Going back ends the film first.");
        ui.Back();
        Pick(ui, MenuCommand.AskRestart);
        Pick(ui, MenuCommand.Deploy);
        TestRunner.AssertTrue(ui.IsPlaying && session.Raid is { StepNumber: 0 } && session.Waves is null, "A restart begins the raid again.");
        ui.Back();
        Pick(ui, MenuCommand.Resume);
        TestRunner.AssertTrue(ui.IsPlaying, "RESUME goes on.");
        ui.Back();
        Pick(ui, MenuCommand.AskQuit);
        Pick(ui, MenuCommand.ToTitle);
        Pick(ui, MenuCommand.AskExit);
        Pick(ui, MenuCommand.Exit);
    }

    private static void SettingsLast()
    {
        string folder = Path.Combine(Path.GetTempPath(), "Dustline-HudTests-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(folder, "settings.json");
        try
        {
            GameUi ui = NewUi(out OutpostSession session, new PlayerSettings(), path);
            Pick(ui, MenuCommand.Settings);
            // The first slider is the field of view: hold it, pull far beyond its end, let go.
            Pick(ui, MenuCommand.Slide);
            float before = session.HorizontalFocalScale;
            (int X, int Y) track = Enumerable.Range(0, 1080).Select(y => (1000, y)).First(at => ui.Point(at.Item1, at.y) && ui.Current == MenuCommand.Slide);
            ui.Press(track.X, track.Y + 10);
            ui.Point(1900, 20);
            TestRunner.AssertTrue(ui.Release(1900, 20) == MenuCommand.Slide && ui.Screen == GameScreen.Settings, "Letting go off a slider chooses nothing else.");
            TestRunner.AssertTrue(session.HorizontalFocalScale < before, "A wider view reaches the camera at once.");
            ui.MoveAside(-1);

            PlayerSettings kept = PlayerSettings.Load(path);
            TestRunner.AssertNear(kept.View, 89f, 0.01f, "Field of view kept in the file");
            File.WriteAllText(path, "{\"View\": 900, \"Mouse\": -3, \"Level\": 77}");
            kept = PlayerSettings.Load(path);
            TestRunner.AssertTrue(kept is { View: 90f, Mouse: 0.3f, Level: 3 }, "Odd values fall back into their range.");
            File.WriteAllText(path, "nonsense");
            TestRunner.AssertTrue(PlayerSettings.Load(path) is { View: 67f, Effects: 80f }, "A broken file gives the usual values.");
            File.WriteAllText(path, "{\"Volume\": 50, \"Music\": 40}");
            TestRunner.AssertTrue(PlayerSettings.Load(path) is { Effects: 50f, Voices: 50f, Music: 20f, Volume: null }, "An older file sounds as it did.");
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    private static void FitsEveryScreen()
    {
        FitsEveryScreen(NewUi(out OutpostSession scene), scene);
        // With the whole rack in the hands, as the waves have it.
        (OutpostSession session, UiSheet sheet) = Game.Value;
        var ui = new GameUi(session, sheet, new PlayerSettings());
        ui.BuildFrame(1920, 1080);
        FitsEveryScreen(ui, session);
    }

    private static void FitsEveryScreen(GameUi ui, OutpostSession session)
    {
        foreach ((int width, int height) in new[] { (640, 480), (1152, 648), (1280, 1024), (1920, 1080), (2560, 1080), (3840, 2160) })
        {
            void Check()
            {
                ArraySegment<OverlayQuad> quads = ui.BuildFrame(width, height).Overlay;
                TestRunner.AssertTrue(quads.Count > 0, $"{ui.Screen} at {width}x{height} is empty.");
                foreach (OverlayQuad quad in quads)
                {
                    // Walls on the radar are cut off by its circle, and a turned arc is empty in its corners.
                    bool isCut = (quad.Kind == OverlayKind.Shape && quad.Picture.Z > 0f) || quad.Turn != 0f;
                    Vector2 low = quad.Middle - quad.Half;
                    Vector2 high = quad.Middle + quad.Half;
                    TestRunner.AssertTrue(isCut || (low.X >= -1f && low.Y >= -1f && high.X <= width + 1f && high.Y <= height + 1f),
                        $"{ui.Screen} at {width}x{height}: {quad.Kind} from {low} to {high} leaves the picture.");
                }
            }

            void Visit(MenuCommand command)
            {
                Pick(ui, command);
                Check();
            }

            void PlayFilm()
            {
                TestRunner.AssertTrue(session.Scene is not null, "A film has to run here.");
                for (int i = 0; session.Scene is not null && i < 60 * 20; i++)
                {
                    session.StepSimulation(MovementInputState.Zero, Step);
                    if (i % 40 == 0)
                    {
                        Check();
                    }
                }

                TestRunner.AssertTrue(session.Scene is null, "A film has to end by itself.");
            }

            // Every step of the raid with its longest words, the radio, the marker on either side, and both endings.
            void CheckRaid()
            {
                Visit(MenuCommand.Missions);
                Visit(MenuCommand.Raid);
                Visit(MenuCommand.Deploy);
                PlayFilm();
                RaidMode raid = session.Raid!;
                for (int number = 0; number < raid.StepCount; number++)
                {
                    foreach (float yaw in (ReadOnlySpan<float>)[0f, 1.6f, 3.1f, -1.6f])
                    {
                        session.Player.TryStandAt(new Vector2(0f, 26f), yaw, 0.3f, session.CollisionWorld);
                        session.Health.Reset();
                        session.StepSimulation(MovementInputState.Zero, Step);
                        Check();
                    }

                    raid.Skip();
                    for (int i = 0; i < 70; i++)
                    {
                        session.Health.Reset();
                        session.StepSimulation(MovementInputState.Zero, Step);
                        if (i % 23 == 0)
                        {
                            Check();
                        }
                    }
                }

                PlayFilm();
                Check();
                TestRunner.AssertTrue(ui.Screen == GameScreen.Result && session.Outcome == true, "The end of the raid has to be checked as well.");
                Visit(MenuCommand.ToTitle);
            }

            Check();
            Visit(MenuCommand.AskExit);
            ui.Back();
            Visit(MenuCommand.Settings);
            ui.Back();
            Visit(MenuCommand.Waves);
            if (ui.Screen == GameScreen.Difficulty)
            {
                Visit(MenuCommand.Level);
            }

            Visit(MenuCommand.AskLevel);
            Visit(MenuCommand.Level);
            Visit(MenuCommand.Deploy);
            for (int i = 0; i < 80; i++)
            {
                session.StepSimulation(MovementInputState.Zero with { Fire = true }, Step);
            }

            Check();
            ui.Back();
            Check();
            Visit(MenuCommand.AskRestart);
            ui.Back();
            session.Health.Hurt(1000f, Vector3.One);
            ui.Play();
            for (int i = 0; i < 240; i++)
            {
                session.StepSimulation(MovementInputState.Zero, Step);
            }

            Check();
            TestRunner.AssertTrue(ui.Screen == GameScreen.Result, "The result has to be checked as well.");
            Visit(MenuCommand.ToTitle);
            CheckRaid();
        }
    }

    private static void SeesOnlyWhatIsInView()
    {
        // The player looks along -Z: one guard ahead, one behind.
        NewUi(out OutpostSession open);
        open.StepSimulation(MovementInputState.Zero, Step);
        TestRunner.AssertTrue(open.Sightings!.HasSeen(0), "The guard ahead has to count as seen.");
        TestRunner.AssertTrue(!open.Sightings.HasSeen(1), "Nobody sees behind themselves.");
        open.Restart();
        TestRunner.AssertTrue(!open.Sightings.HasSeen(0), "A new start forgets who was seen.");

        NewUi(out OutpostSession walled, new AxisAlignedBox(new(-10f, 0f, -11f), new(10f, 4f, -10f)));
        for (int i = 0; i < 60; i++)
        {
            walled.StepSimulation(MovementInputState.Zero, Step);
        }

        TestRunner.AssertTrue(!walled.Sightings!.HasSeen(0), "Nobody sees through a wall.");
    }

    private static void ArcPointsAtWatcher()
    {
        // The guard stands to the right of the player, who looks along -Z, and faces them.
        OutpostSession session = GuardTests.NewScene([new Vector2(12f, 0f)], -90f);
        var ui = new GameUi(session, Sheet.Value, new PlayerSettings());
        ui.Play();
        OverlayQuad[] Arcs() => [.. ui.BuildFrame(1920, 1080).Overlay.Where(quad => quad.Kind == OverlayKind.Picture)];
        TestRunner.AssertTrue(Arcs().Length == 0, "Nobody has noticed anything yet.");
        for (int i = 0; i < 300 && session.Squad!.Guards[0].Awareness < 0.3f; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        OverlayQuad[] arcs = Arcs();
        TestRunner.AssertTrue(arcs.Length == 1, $"One guard gives one arc, not {arcs.Length}.");
        TestRunner.AssertNear(arcs[0].Turn, MathF.PI / 2f, 0.1f, "The arc points to the right");
        for (int i = 0; i < 300 && session.Squad!.Guards[0].Alert != Dustline.Game.AI.GuardAlert.Fight; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        TestRunner.AssertTrue(Arcs().Length == 0, "In a fight nobody is still noticing.");
    }

    private sealed class NoRenderer : IRenderer
    {
        public void Resize(int viewportWidth, int viewportHeight)
        {
        }

        public void Render(in RenderFrameState frame)
        {
        }

        public void Dispose()
        {
        }
    }

    private static void WindowObeysMenus()
    {
        GameUi ui = NewUi(out OutpostSession session);
        using var window = new GameWindow(session, new GameConfiguration(new GraphicsConfig(), new InputConfig(), new AudioConfig()), isFullscreen: false, (_, _, _) => (new NoRenderer(), null), ui: ui);
        void Raise(string handler, EventArgs e) =>
            typeof(GameWindow).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic, [e.GetType()])!.Invoke(window, [e]);
        void Press(Keys key)
        {
            Raise("OnKeyDown", new KeyEventArgs(key));
            Raise("OnKeyUp", new KeyEventArgs(key));
        }

        void PassTime()
        {
            Thread.Sleep(60);
            typeof(GameWindow).GetMethod("AdvanceSimulation", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
        }

        float Clock() => session.Combat!.Weapon.Seconds;
        float before = Clock();
        PassTime();
        TestRunner.AssertTrue(Clock() == before, "The game must not run behind the title.");
        Press(Keys.Escape);
        TestRunner.AssertTrue(ui.Screen == GameScreen.Exit && !window.IsDisposed, "Esc asks before the game closes.");
        Press(Keys.Escape);
        ui.BuildFrame(window.ClientSize.Width, window.ClientSize.Height);

        Press(Keys.Enter);
        TestRunner.AssertTrue(ui.Screen == GameScreen.Missions, "Enter leads to the missions.");
        ui.BuildFrame(window.ClientSize.Width, window.ClientSize.Height);
        Press(Keys.Enter);
        TestRunner.AssertTrue(ui.Screen == GameScreen.Orders, "Enter leads to the briefing.");
        ui.BuildFrame(window.ClientSize.Width, window.ClientSize.Height);
        Press(Keys.Enter);
        before = Clock();
        PassTime();
        TestRunner.AssertTrue(ui.IsPlaying && Clock() > before, "Enter again starts the game.");
        PassTime();
        for (int i = 0; i < 10; i++)
        {
            PassTime();
        }

        Press(Keys.Escape);
        PassTime();
        TestRunner.AssertTrue(ui.IsPlaying && session.Scene is null, "Esc first ends the film.");
        Press(Keys.Escape);
        before = Clock();
        PassTime();
        TestRunner.AssertTrue(ui.Screen == GameScreen.Paused && Clock() == before, "Esc stops the game.");
        Press(Keys.Escape);
        TestRunner.AssertTrue(ui.IsPlaying, "Esc again goes on.");
        Raise("OnDeactivate", EventArgs.Empty);
        TestRunner.AssertTrue(ui.Screen == GameScreen.Paused, "Losing the focus stops the game.");

        // A click beside the rows does nothing, one on the first row resumes without firing.
        int rounds = session.Combat!.Weapon.Magazine;
        void Click(int x, int y)
        {
            Raise("OnMouseMove", new MouseEventArgs(MouseButtons.None, 0, x, y, 0));
            Raise("OnMouseDown", new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
            Raise("OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
        }

        ui.BuildFrame(window.ClientSize.Width, window.ClientSize.Height);
        Click(window.ClientSize.Width / 2, 5);
        TestRunner.AssertTrue(ui.Screen == GameScreen.Paused, "A click beside the menu does nothing.");
        int row = Enumerable.Range(0, window.ClientSize.Height).First(y => ui.Point(200, y) && ui.Current == MenuCommand.Resume);
        Click(200, row + 5);
        PassTime();
        TestRunner.AssertTrue(ui.IsPlaying && session.Combat.Weapon.Magazine == rounds, "A click on Resume goes on and does not fire.");

        // Windows speeds the pointer up as the hand gets faster, so the pointer must not turn the view.
        float yaw = session.Player.YawRadians;
        Point middle = new(window.ClientSize.Width / 2, window.ClientSize.Height / 2);
        Raise("OnMouseMove", new MouseEventArgs(MouseButtons.None, 0, middle.X, middle.Y, 0));
        Raise("OnMouseMove", new MouseEventArgs(MouseButtons.None, 0, middle.X + 50, middle.Y, 0));
        PassTime();
        TestRunner.AssertTrue(session.Player.YawRadians == yaw, "The pointer turned the view.");

        // The window shows as much of the last step as has passed since.
        T Private<T>(string field) => (T)typeof(GameWindow).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
        Raise("OnKeyDown", new KeyEventArgs(Keys.W));
        PassTime();
        PassTime();
        var collector = Private<WinFormsInputCollector>("_inputCollector");
        collector.OnMouseMoved(40, 0);
        var drawn = (Dustline.Engine.Rendering.RenderFrameState)typeof(GameWindow)
            .GetMethod("BuildFrame", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
        float part = (float)Private<Dustline.Engine.Core.FixedTimestepLoop>("_timestepLoop").InterpolationAlpha;
        System.Numerics.Vector2 look = collector.PendingLook(session.Combat.Weapon.Aim, session.Combat.Weapon.IsScoped);
        TestRunner.AssertTrue(look.X > 0f && look.Y == 0f, "The mouse is not heard between steps.");
        TestRunner.AssertTrue(drawn.Camera.Equals(session.BuildRenderFrame(part, look).Camera), "The window draws another moment.");
        TestRunner.AssertTrue(!drawn.Camera.Equals(session.BuildRenderFrame().Camera), "The window draws whole steps only.");
    }

    private static void RawMouseReadsMovement()
    {
        // RAWINPUT of 64-bit Windows: 24 bytes of header, then RAWMOUSE with its movement at byte 12 and 16.
        static byte[] Packet(uint device, ushort flags, int right, int down)
        {
            var packet = new byte[48];
            BitConverter.TryWriteBytes(packet.AsSpan(0), device);
            BitConverter.TryWriteBytes(packet.AsSpan(24), flags);
            BitConverter.TryWriteBytes(packet.AsSpan(36), right);
            BitConverter.TryWriteBytes(packet.AsSpan(40), down);
            return packet;
        }

        TestRunner.AssertTrue(RawMouse.TryParse(Packet(0, 0, 7, -3), out int right, out int down) && right == 7 && down == -3, $"Read {right}, {down} instead of 7, -3.");
        TestRunner.AssertTrue(!RawMouse.TryParse(Packet(1, 0, 7, -3), out _, out _), "A keyboard moves nothing.");
        TestRunner.AssertTrue(!RawMouse.TryParse(Packet(0, 1, 32000, 32000), out _, out _), "A place on the screen is no movement.");
        TestRunner.AssertTrue(!RawMouse.TryParse(Packet(0, 0, 7, -3).AsSpan(0, 30), out _, out _), "Half a packet is none.");
    }

    private static void AllocatesNothing()
    {
        // The strip of guns shows and goes again meanwhile.
        OutpostSession session = GuardTests.NewScene([new Vector2(0f, -30f), new Vector2(0f, 30f)], 180f);
        var ui = new GameUi(session, Game.Value.Sheet, new PlayerSettings());
        ui.Play();
        void Frame()
        {
            session.StepSimulation(MovementInputState.Zero, Step);
            ui.BuildFrame(1920, 1080);
        }

        // Code that is still being optimised boxes a number here and there, so it gets time to settle.
        for (int i = 0; i < 960; i++)
        {
            Frame();
            Thread.Sleep(i % 120 == 0 ? 150 : 0);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 120; i++)
        {
            Frame();
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        TestRunner.AssertTrue(allocated == 0, $"120 frames allocated {allocated} bytes.");
    }
}
