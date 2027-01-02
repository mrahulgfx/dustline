using System.Diagnostics;
using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Game.Configuration;
using Dustline.Game.World;

namespace Dustline.Game.UI;

/// <summary>Joins the HUD and the menus with the level: which page is up, what is lit, and what a choice does.</summary>
public sealed class GameUi
{
    private OutpostSession _session;
    private readonly PlayerSettings _settings;
    private readonly string? _settingsPath;
    private readonly Canvas _canvas;
    private readonly GameMenu _menu;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    // The slider that follows the mouse for as long as its button is down, even when it slips off.
    private MenuPage.Entry? _held;
    private string? _sound;
    private double _drawnAt;
    private float _mapMeters = 90f;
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
        Follow(session);
    }

    /// <summary>The mission that should be loaded, by the name of its folder.</summary>
    public string WantedMission { get; private set; } = RaidPlan.Missions[0];

    /// <summary>Goes on with another session, whose level has just been loaded.</summary>
    public void Follow(OutpostSession session)
    {
        _session = session;
        _menu.Session = session;
        WantedMission = _menu.IsFresh ? session.Level.Name : WantedMission;
        _menu.IsFresh = false;
        _menu.IsReady = WantedMission == session.Level.Name;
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

    /// <summary>Whether lights move. Windows has a setting for people whom that bothers.</summary>
    public bool HasMotion { get; init; } = true;

    /// <summary>Whether the field computer is before the player's eyes.</summary>
    public bool IsMapOpen { get; private set; }

    /// <summary>Takes the field computer out or puts it away.</summary>
    public void ToggleMap()
    {
        IsMapOpen = !IsMapOpen && IsPlaying && _session.Scene is null && _session.Health.IsAlive && _session.Raid?.Work is null;
        _sound = Moves;
    }

    /// <summary>Nearer or farther.</summary>
    public void ZoomMap(int notches) => _mapMeters = Math.Clamp(_mapMeters * MathF.Pow(1.18f, notches), FieldMap.NarrowestMeters, FieldMap.WidestMeters);

    /// <summary>The page that is up, for checks.</summary>
    internal MenuPage Page => _menu.Page;

    /// <summary>What the menu wants to be heard since the last call, or null.</summary>
    public string? TakeSound() => Interlocked.Exchange(ref _sound, null);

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
            Light((_menu.Page.Focus + entries + count) % count);
        }
    }

    /// <summary>Left or right: moves a slider that is lit, and otherwise goes to the next entry.</summary>
    public void MoveAside(int way)
    {
        if (Current == MenuCommand.Slide)
        {
            _settings.Nudge((Dial)Lit.Number, way);
            _sound = Moves;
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

        Light(index);
        return true;
    }

    /// <summary>The mouse button went down: takes hold of a slider.</summary>
    public void Press(int pixelX, int pixelY)
    {
        if (!Point(pixelX, pixelY))
        {
            return;
        }

        _menu.Page.IsPressed = true;
        if (Lit.Command == MenuCommand.Slide)
        {
            _held = Lit;
            Slide(Lit, new Vector2(pixelX, pixelY) / _canvas.Scale);
        }
    }

    /// <summary>The mouse button came up again: chooses what is under it.</summary>
    public MenuCommand Release(int pixelX, int pixelY)
    {
        _menu.Page.IsPressed = false;
        if (_held is not null)
        {
            _held = null;
            _sound = Moves;
            SaveSettings();
            return MenuCommand.Slide;
        }

        return Point(pixelX, pixelY) ? Choose() : MenuCommand.None;
    }

    /// <summary>Escape: one step back, or into the pause menu.</summary>
    public void Back()
    {
        if (IsMapOpen)
        {
            ToggleMap();
            return;
        }

        _sound = IsPlaying ? _sound : Leads(MenuCommand.Cancel);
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
            case GameScreen.Result or GameScreen.Ending:
                break;
            case GameScreen.Orders:
                Show(WantedMission == RaidPlan.Training ? GameScreen.Title : GameScreen.Missions);
                break;
            case GameScreen.Difficulty or GameScreen.Briefing or GameScreen.Missions:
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
        _sound = command == MenuCommand.None ? _sound : Leads(command);
        switch (command)
        {
            case MenuCommand.Missions:
                Show(GameScreen.Missions);
                break;
            case MenuCommand.Raid:
                Want(RaidPlan.Missions[number]);
                // From the page of the last mission too: the place behind it goes on as if nothing had happened.
                if (_home != GameScreen.Title)
                {
                    _session.StartPatrols(_settings.Difficulty);
                    _home = GameScreen.Title;
                }

                Show(GameScreen.Orders);
                break;
            case MenuCommand.Training:
                Want(RaidPlan.Training);
                Show(GameScreen.Orders);
                break;
            case MenuCommand.Ending:
                _endingSince = _clock.Elapsed.TotalSeconds;
                Show(GameScreen.Ending);
                break;
            case MenuCommand.Waves:
                // From the last page of the story too.
                _home = GameScreen.Title;
                // They are fought at the outpost.
                Want(RaidPlan.Missions[0]);
                // Always asked, with the last answer lit up: one of them has no end, and nobody should miss it.
                Show(GameScreen.Difficulty);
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
                    _session.StartRaid(_session.Level.Name == RaidPlan.Training ? Difficulty.All[0] : _settings.Difficulty, hasOpening: Screen == GameScreen.Orders);
                }

                Play();
                break;
            case MenuCommand.Resume:
                Play();
                break;
            case MenuCommand.Settings:
                Show(GameScreen.Settings);
                break;
            case MenuCommand.SettingsPage:
                _menu.SettingsPage = number;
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
            KeepBestWave();
            Show(GameScreen.Result);
        }

        LoadAhead();
        IsMapOpen &= IsPlaying && _session.Scene is null && _session.Health.IsAlive;

        RenderFrameState frame = HasMusic
            ? _session.BuildMenuFrame(isOverview: Screen is GameScreen.Briefing or GameScreen.Orders, (float)_clock.Elapsed.TotalSeconds)
            : IsMapOpen ? _session.BuildMapFrame(_mapMeters) : _session.BuildRenderFrame(part, look);
        _canvas.Begin(pixelWidth, pixelHeight, isMenu: !IsPlaying);
        if (IsMapOpen)
        {
            FieldMap.Draw(_canvas, _session, _mapMeters);
        }
        else if (IsPlaying)
        {
            Hud.Draw(_canvas, _session, frame.Camera);
        }
        else
        {
            double now = _clock.Elapsed.TotalSeconds;
            _menu.EndingSeconds = HasMotion ? (float)(now - _endingSince) : 1000f;
            _menu.Draw(_canvas, Screen, HasMotion ? (float)Math.Min(now - _drawnAt, 0.1) : 1f);
            _drawnAt = now;
        }

        return frame with { Overlay = _canvas.Quads };
    }

    /// <summary>The mission somebody looks at in the list is read before they choose it. Passing over one does nothing.</summary>
    private void LoadAhead()
    {
        int number = Screen == GameScreen.Missions && Current == MenuCommand.Raid ? Lit.Number : -1;
        double now = _clock.Elapsed.TotalSeconds;
        if (number != _looksAt)
        {
            (_looksAt, _looksSince) = (number, now);
        }
        else if (number >= 0 && now - _looksSince > LoadsAheadAfterSeconds && WantedMission != RaidPlan.Missions[number])
        {
            Want(RaidPlan.Missions[number]);
        }
    }

    private double _endingSince;

    private void KeepBestWave()
    {
        if (_session.Waves is WaveMode waves && waves.Wave > _settings.BestWave)
        {
            _settings.BestWave = waves.Wave;
            if (_settingsPath is not null)
            {
                _settings.Save(_settingsPath);
            }
        }
    }

    private const double LoadsAheadAfterSeconds = 0.25;
    private int _looksAt = -1;
    private double _looksSince;

    private void Want(string mission)
    {
        if (!RaidPlan.IsKnown(_session.Level.Name))
        {
            // A level made for a check stays as it is.
            return;
        }

        WantedMission = mission;
        _menu.Plan = RaidPlan.Load(OutpostAssets.Root, mission);
        _menu.IsReady = mission == _session.Level.Name;
    }

    private const string Moves = "menu_move";

    /// <summary>The sound of a choice: into the mission, back, or on.</summary>
    private static string Leads(MenuCommand command) => command switch
    {
        MenuCommand.Deploy or MenuCommand.Resume => "menu_deploy",
        MenuCommand.Cancel or MenuCommand.ToTitle => "menu_back",
        _ => "menu_choose"
    };

    private void Light(int entry)
    {
        if (_menu.Page.Focus != entry)
        {
            _menu.Page.Focus = entry;
            _sound = Moves;
        }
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
