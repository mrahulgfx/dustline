using System.Numerics;
using System.Reflection;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Game.Configuration;
using Dustline.Game.Platform;
using Dustline.Game.UI;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

internal static class HudTests
{
    private const float Step = 1f / 60f;

    public static void Register(TestRunner runner)
    {
        runner.Run("HUD: the menus lead where they say, by keyboard and by mouse", MenusLeadSomewhere);
        runner.Run("HUD: everything stays inside the picture on narrow, usual and wide screens", FitsEveryScreen);
        runner.Run("HUD: a guard counts as seen in view, not behind the player or a wall, and is forgotten on restart", SeesOnlyWhatIsInView);
        runner.Run("HUD: drawing it allocates nothing", AllocatesNothing);
        runner.Run("HUD: the window hands keys, mouse and focus to the menus, and the game stands still behind them", WindowObeysMenus);
    }

    internal static readonly Lazy<FontAtlas> Font = new(() => FontAtlas.Bake(GameUi.FontPath(OutpostAssets.Root), Canvas.ScaleFor(1080)));

    private static GameUi NewUi(out OutpostSession session, params AxisAlignedBox[] boxes)
    {
        session = GuardTests.NewScene([new Vector2(0f, -30f), new Vector2(0f, 30f)], 180f, boxes);
        return new GameUi(session, Font.Value);
    }

    private static void MenusLeadSomewhere()
    {
        GameUi ui = NewUi(out OutpostSession session);
        TestRunner.AssertTrue(ui.Screen == GameScreen.Start, "The game opens with the start menu.");
        ui.Pause();
        TestRunner.AssertTrue(ui.Screen == GameScreen.Start, "There is nothing to pause in the start menu.");
        TestRunner.AssertTrue(ui.Choose() == MenuChoice.Play && ui.IsPlaying, "The first choice plays the outpost.");
        TestRunner.AssertTrue(ui.Choose() == MenuChoice.None && ui.IsPlaying, "Nothing can be chosen while playing.");

        ui.Pause();
        TestRunner.AssertTrue(ui.Choose() == MenuChoice.Resume && ui.IsPlaying, "The first choice of the pause menu goes on.");

        session.StepSimulation(MovementInputState.Zero with { MoveAxes = Vector2.UnitX }, Step);
        ui.Pause();
        ui.Move(1);
        TestRunner.AssertTrue(ui.Choose() == MenuChoice.Restart && ui.IsPlaying && session.Player.Position == Vector2.Zero, "Restart puts the player back.");

        ui.Pause();
        ui.Move(-1);
        TestRunner.AssertTrue(ui.Choose() == MenuChoice.Quit, "Up from the first choice is the last one.");
        ui.Move(-1);
        TestRunner.AssertTrue(ui.Choose() == MenuChoice.MainMenu && ui.Screen == GameScreen.Start, "The main menu is one above.");

        // Every row the pointer can light up, from top to bottom.
        int lit = 0;
        ui.Choose();
        ui.Pause();
        ui.BuildFrame(1920, 1080);
        TestRunner.AssertTrue(!ui.Point(1500, 600, 1080) && !ui.Point(200, 100, 1080), "Beside the rows there is nothing to choose.");
        for (int y = 0; y < 1080; y += 5)
        {
            if (ui.Point(200, y, 1080))
            {
                lit++;
            }
        }

        TestRunner.AssertTrue(lit is > 45 and < 56, $"Four rows of 65 pixels should answer the pointer, got {lit * 5} pixels.");
    }

    private static void FitsEveryScreen()
    {
        GameUi ui = NewUi(out OutpostSession session);
        void Check(int width, int height, string screen)
        {
            ArraySegment<OverlayQuad> quads = ui.BuildFrame(width, height).Overlay;
            TestRunner.AssertTrue(quads.Count > 0, $"{screen} at {width}x{height} is empty.");
            foreach (OverlayQuad quad in quads)
            {
                // Walls on the radar are cut off by its circle.
                bool isCut = quad.Kind != OverlayKind.Glyph && quad.Picture.Z > 0f;
                Vector2 low = quad.Middle - quad.Half;
                Vector2 high = quad.Middle + quad.Half;
                TestRunner.AssertTrue(isCut || (low.X >= -0.5f && low.Y >= -0.5f && high.X <= width + 0.5f && high.Y <= height + 0.5f),
                    $"{screen} at {width}x{height}: {quad.Kind} from {low} to {high} leaves the picture.");
            }
        }

        foreach ((int width, int height) in new[] { (640, 480), (1152, 648), (1920, 1080), (2560, 1080), (3840, 2160) })
        {
            ui.BuildFrame(width, height);
            Check(width, height, "Start menu");
            ui.Play();
            Check(width, height, "HUD");
            session.Health.Hurt(1000f, Vector3.One);
            Check(width, height, "Death");
            session.Restart();
            ui.Pause();
            Check(width, height, "Pause menu");
            ui.Move(2);
            ui.Choose();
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
        TestRunner.AssertTrue(Clock() == before, "The game must not run behind the start menu.");
        Press(Keys.Escape);
        TestRunner.AssertTrue(ui.Screen == GameScreen.Start && !window.IsDisposed, "Esc must not close the start menu.");

        Press(Keys.Enter);
        PassTime();
        TestRunner.AssertTrue(ui.IsPlaying && Clock() > before, "Enter starts the game.");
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

        Click(window.ClientSize.Width - 20, 20);
        TestRunner.AssertTrue(ui.Screen == GameScreen.Paused, "A click beside the menu does nothing.");
        Click(120, (int)(window.ClientSize.Height * 0.42f) + 10);
        PassTime();
        TestRunner.AssertTrue(ui.IsPlaying && session.Combat.Weapon.Magazine == rounds, "A click on Resume goes on and does not fire.");
    }

    private static void AllocatesNothing()
    {
        GameUi ui = NewUi(out OutpostSession session);
        ui.Play();
        void Frame()
        {
            session.StepSimulation(MovementInputState.Zero, Step);
            ui.BuildFrame(1920, 1080);
        }

        for (int i = 0; i < 120; i++)
        {
            Frame();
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
