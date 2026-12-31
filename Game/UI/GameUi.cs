using System.Diagnostics;
using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Game.Configuration;
using Dustline.Game.World;

namespace Dustline.Game.UI;

/// <summary>Joins the HUD and the menus with the level: which page is up, what is lit, and what a choice does.</summary>
public sealed class GameUi
{
    private readonly OutpostSession _session;
    private readonly PlayerSettings _settings;
    private readonly string? _settingsPath;
    private readonly Canvas _canvas;
    private readonly GameMenu _menu;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    // The slider that follows the mouse for as long as its button is down, even when it slips off.
    private MenuPage.Entry? _held;
    // Where the settings and the questions lead back to.
    private GameScreen _home = GameScreen.Title;

    /// <param name="session">The level.</param>
    /// <param name="sheet">Letters, icons and logo.</param>
    /// <param name="settings">The player's choices.</param>
    /// <param name="settingsPath">Where a change is kept, or null to forget it.</param>
    public GameUi(OutpostSession session, UiSheet sheet, PlayerSettings settings, string? settingsPath = null)
    {
        _session = session;
        _settings = settings;
        _settingsPath = settingsPath;
        _canvas = new Canvas(sheet);
        _menu = new GameMenu(session, settings);
        session.EndsWithDeath = true;
        session.ShowsScenes = true;
        if (session.Combat is not null)
        {
            // The HUD has a crosshair of its own.
            session.Combat.ShowsCrosshair = false;
        }

        ApplySettings();
    }

    public GameScreen Screen { get; private set; } = GameScreen.Title;

    public bool IsPlaying => Screen == GameScreen.Playing;

    /// <summary>Whether the title or a page that leads from it is up, where the tune plays.</summary>
    public bool HasMusic => !IsPlaying && _home == GameScreen.Title;

    /// <summary>What Enter would choose.</summary>
    public MenuCommand Current => IsPlaying || _menu.Page.Entries.Count == 0 ? MenuCommand.None : Lit.Command;

    private MenuPage.Entry Lit => _menu.Page.Entries[Math.Min(_menu.Page.Focus, _menu.Page.Entries.Count - 1)];

    /// <summary>Goes straight into the outpost.</summary>
    public void Play()
    {
        _home = GameScreen.Paused;
        Show(GameScreen.Playing);
    }

    public void Pause()
    {
        if (IsPlaying)
        {
            Show(GameScreen.Paused);
        }
    }

    /// <summary>Lights up the next entry in either direction, and round at the ends.</summary>
    public void Move(int entries)
    {
        int count = _menu.Page.Entries.Count;
        if (!IsPlaying && count > 0)
        {
            _menu.Page.Focus = (_menu.Page.Focus + entries + count) % count;
        }
    }

    /// <summary>Left or right: moves a slider that is lit, and otherwise goes to the next entry.</summary>
    public void MoveAside(int way)
    {
        if (Current == MenuCommand.Slide)
        {
            _settings.Nudge((Dial)Lit.Number, way);
            ApplySettings();
            SaveSettings();
        }
        else
        {
            Move(way);
        }
    }

    /// <summary>The pointer has moved. Says whether it is on anything that can be chosen.</summary>
    public bool Point(int pixelX, int pixelY)
    {
        Vector2 at = new Vector2(pixelX, pixelY) / _canvas.Scale;
        if (_held is MenuPage.Entry slider)
        {
            Slide(slider, at);
            return true;
        }

        if (IndexAt(at) is not int index)
        {
            return false;
        }

        _menu.Page.Focus = index;
        return true;
    }

    /// <summary>The mouse button went down: takes hold of a slider.</summary>
    public void Press(int pixelX, int pixelY)
    {
        if (Point(pixelX, pixelY) && Lit.Command == MenuCommand.Slide)
        {
            _held = Lit;
            Slide(Lit, new Vector2(pixelX, pixelY) / _canvas.Scale);
        }
    }

    /// <summary>The mouse button came up again: chooses what is under it.</summary>
    public MenuCommand Release(int pixelX, int pixelY)
    {
        if (_held is not null)
        {
            _held = null;
            SaveSettings();
            return MenuCommand.Slide;
        }

        return Point(pixelX, pixelY) ? Choose() : MenuCommand.None;
    }

    /// <summary>Escape: one step back, or into the pause menu.</summary>
    public void Back()
    {
        switch (Screen)
        {
            case GameScreen.Playing when _session.Scene is not null:
                _session.SkipScene();
                break;
            case GameScreen.Playing:
                Pause();
                break;
            case GameScreen.Paused:
                Play();
                break;
            case GameScreen.Title:
                Show(GameScreen.Exit);
                break;
            case GameScreen.Result:
                break;
            case GameScreen.Difficulty or GameScreen.Briefing or GameScreen.Orders:
                Show(GameScreen.Title);
                break;
            default:
                Show(_home);
                break;
        }
    }

    /// <summary>Does what is lit up.</summary>
    /// <returns>The command. Leaving the program is left to the window.</returns>
    public MenuCommand Choose()
    {
        MenuCommand command = Current;
        int number = command == MenuCommand.None ? 0 : Lit.Number;
        switch (command)
        {
            case MenuCommand.Raid:
                Show(GameScreen.Orders);
                break;
            case MenuCommand.Waves:
                // Asked once and then remembered. The step at the top of the page leads back to it.
                Show(_settings.HasChosenLevel ? GameScreen.Briefing : GameScreen.Difficulty);
                break;
            case MenuCommand.AskLevel:
                Show(GameScreen.Difficulty);
                break;
            case MenuCommand.Level:
                SetLevel(number);
                Show(GameScreen.Briefing);
                break;
            case MenuCommand.SetLevel:
                SetLevel(number);
                break;
            case MenuCommand.Deploy:
                if (Screen == GameScreen.Briefing || (Screen != GameScreen.Orders && _session.Waves is not null))
                {
                    _session.StartWaves(_settings.Difficulty);
                }
                else
                {
                    // Whoever starts again has seen the place.
                    _session.StartRaid(_settings.Difficulty, hasOpening: Screen == GameScreen.Orders);
                }

                Play();
                break;
            case MenuCommand.Resume:
                Play();
                break;
            case MenuCommand.Settings:
                Show(GameScreen.Settings);
                break;
            case MenuCommand.AskExit:
                Show(GameScreen.Exit);
                break;
            case MenuCommand.AskRestart:
                Show(GameScreen.Restart);
                break;
            case MenuCommand.AskQuit:
                Show(GameScreen.Quit);
                break;
            case MenuCommand.Cancel:
                Show(_home);
                break;
            case MenuCommand.ToTitle:
                _session.StartPatrols(_settings.Difficulty);
                _home = GameScreen.Title;
                Show(GameScreen.Title);
                break;
        }

        return command;
    }

    /// <summary>The picture of this moment with what lies over it.</summary>
    public RenderFrameState BuildFrame(int pixelWidth, int pixelHeight, float part = 1f, Vector2 look = default)
    {
        if (IsPlaying && _session.Outcome is not null)
        {
            Show(GameScreen.Result);
        }

        RenderFrameState frame = HasMusic
            ? _session.BuildMenuFrame(isOverview: Screen is GameScreen.Briefing or GameScreen.Orders, (float)_clock.Elapsed.TotalSeconds)
            : _session.BuildRenderFrame(part, look);
        _canvas.Begin(pixelWidth, pixelHeight, isMenu: !IsPlaying);
        if (IsPlaying)
        {
            Hud.Draw(_canvas, _session, frame.Camera);
        }
        else
        {
            _menu.Draw(_canvas, Screen);
        }

        return frame with { Overlay = _canvas.Quads };
    }

    private void Show(GameScreen screen)
    {
        Screen = screen;
        _held = null;
        // What was on the last page can no longer be chosen. The new one is there once it has been drawn.
        _menu.Page.Clear();
        _menu.Page.Focus = _menu.FirstFocus(screen);
    }

    private int? IndexAt(Vector2 at)
    {
        for (int i = 0; i < _menu.Page.Entries.Count; i++)
        {
            if (_menu.Page.Entries[i].Holds(at))
            {
                return i;
            }
        }

        return null;
    }

    private void Slide(MenuPage.Entry slider, Vector2 at)
    {
        _settings.Slide((Dial)slider.Number, slider.ShareAt(at.X));
        ApplySettings();
    }

    private void SetLevel(int level)
    {
        _settings.Level = level;
        _settings.HasChosenLevel = true;
        ApplySettings();
        SaveSettings();
    }

    private void ApplySettings()
    {
        _session.HorizontalFocalScale = _settings.HorizontalFocalScale;
        if (_session.Squad is not null)
        {
            _session.Squad.Difficulty = _settings.Difficulty;
        }
    }

    private void SaveSettings()
    {
        if (_settingsPath is not null)
        {
            _settings.Save(_settingsPath);
        }
    }
}
