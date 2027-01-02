using System.Diagnostics;
using System.Runtime.InteropServices;
using Dustline.Engine.Core;
using Dustline.Engine.Input;
using Dustline.Engine.Rendering;
using Dustline.Game.Configuration;
using Dustline.Game.UI;
using Dustline.Game.World;

namespace Dustline.Game.Platform;

/// <summary>
/// Thin Windows Forms application shell hosting the real-time loop, input forwarding,
/// and an injected <see cref="IRenderer"/> backend (DirectX 12 swap chain or GDI+ software fallback).
/// </summary>
public sealed class GameWindow : Form
{
    private OutpostSession _session;
    private readonly WinFormsInputCollector _inputCollector;
    private readonly FixedTimestepLoop _timestepLoop;
    private readonly IRenderer _renderer;
    private readonly Action<Graphics>? _presentToSurface;
    private readonly Action<float> _stepSimulationCallback;
    private readonly Stopwatch _frameClock;
    private readonly System.Windows.Forms.Timer? _softwareFrameTimer;

    private volatile bool _loopActive;
    private bool _mouseCaptured;
    private readonly LiveRefresh? _live;
    private readonly GameUi? _ui;
    private readonly PlayerSettings? _settings;
    private readonly bool _staysOutOfTheWay;
    private readonly Cursor _pointer = Pointer.Create(Screen.PrimaryScreen!.Bounds.Height, isLit: false);
    private readonly Cursor _litPointer = Pointer.Create(Screen.PrimaryScreen!.Bounds.Height, isLit: true);

    /// <summary>
    /// Creates the host window and initializes the graphics backend once the Win32 window handle exists.
    /// </summary>
    /// <param name="session">The level being played.</param>
    /// <param name="configuration">Window size and controls.</param>
    /// <param name="isFullscreen">Fills the main screen instead of opening a window.</param>
    /// <param name="createRenderer">Makes the renderer for a window handle and its size.</param>
    /// <param name="live">Starts the game again when its files change. Only in the live version.</param>
    /// <param name="ui">The HUD and the menus. Without them the game starts at once and Esc closes it.</param>
    /// <param name="settings">The player's own mouse speed.</param>
    /// <param name="staysOutOfTheWay">For checks: beside the screen, without the keyboard and without a button in the taskbar.</param>
    public GameWindow(
        OutpostSession session,
        GameConfiguration configuration,
        bool isFullscreen,
        Func<nint, int, int, (IRenderer Renderer, Action<Graphics>? PresentToSurface)> createRenderer,
        LiveRefresh? live = null,
        GameUi? ui = null,
        PlayerSettings? settings = null,
        bool staysOutOfTheWay = false)
    {
        _staysOutOfTheWay = staysOutOfTheWay;
        _live = live;
        _settings = settings;
        _session = session ?? throw new ArgumentNullException(nameof(session));
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(createRenderer);

        _inputCollector = new WinFormsInputCollector(configuration.Input);
        _timestepLoop = new FixedTimestepLoop();
        // Cache the step delegate once to avoid allocating an Action<float> on every frame tick.
        _stepSimulationCallback = StepSimulation;
        _frameClock = Stopwatch.StartNew();

        Text = "Dustline";
        Cursor = _pointer;
        StartPosition = isFullscreen ? FormStartPosition.Manual : FormStartPosition.CenterScreen;
        if (isFullscreen)
        {
            // A window without a frame over the whole screen: Alt+Tab stays instant and the desktop keeps its resolution.
            FormBorderStyle = FormBorderStyle.None;
            Bounds = Screen.PrimaryScreen!.Bounds;
        }
        else
        {
            ClientSize = new Size(configuration.Graphics.WindowWidth, configuration.Graphics.WindowHeight);
        }

        if (staysOutOfTheWay)
        {
            // Before the window exists: a change of these later would replace it under the renderer.
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, 0);
            ShowInTaskbar = false;
        }

        (_renderer, _presentToSurface) = createRenderer(Handle, ClientSize.Width, ClientSize.Height);
        // The software preview cannot draw a menu, so nobody may have to get past one.
        _ui = _presentToSurface is null ? ui : null;

        if (_presentToSurface is null)
        {
            // DirectX 12 owns the swap chain directly on this HWND; disable GDI+ double-buffering
            // and background erasure so WinForms never paints over hardware-presented frames.
            DoubleBuffered = false;
            SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }
        else
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            int timerIntervalMs = Math.Clamp((int)Math.Round(1000.0 / configuration.Graphics.TargetFrameRate) - 1, 1, 50);
            _softwareFrameTimer = new System.Windows.Forms.Timer { Interval = timerIntervalMs };
            _softwareFrameTimer.Tick += (_, _) => OnSoftwareFrameTick();
        }

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape && _ui is null)
            {
                Close();
                return;
            }

            if (e.KeyCode == Keys.F5 && _live is not null)
            {
                StartAgain();
                return;
            }

            if (_ui is not null && e.KeyCode == Keys.Escape)
            {
                _ui.Back();
                FollowScreen();
                return;
            }

            if (_ui is { IsPlaying: false })
            {
                OnMenuKey(e.KeyCode);
                return;
            }

            if (e.KeyCode == Keys.M && _ui is not null)
            {
                _ui.ToggleMap();
                return;
            }

            _inputCollector.OnKeyDown(e.KeyCode);
        };
        Activated += (_, _) =>
        {
            // In a window the pointer may still be on its way to the title bar.
            if (isFullscreen && _ui is not { IsPlaying: false })
            {
                CaptureMouse();
            }
        };
        KeyUp += (_, e) => _inputCollector.OnKeyUp(e.KeyCode);
        Deactivate += (_, _) =>
        {
            LetGo();
            // The live version loses the focus to the editor all the time and has to play on.
            if (_live is null)
            {
                _ui?.Pause();
            }
        };
        MouseDown += (_, e) =>
        {
            if (_ui is { IsPlaying: false })
            {
                if (e.Button == MouseButtons.Left)
                {
                    _ui.Press(e.X, e.Y);
                }

                return;
            }

            if (!_mouseCaptured)
            {
                // The first click only takes hold of the mouse; it must not fire.
                CaptureMouse();
                return;
            }

            _inputCollector.OnMouseButton(e.Button, isDown: true);
        };
        MouseUp += (_, e) =>
        {
            if (_ui is { IsPlaying: false })
            {
                if (e.Button == MouseButtons.Left)
                {
                    Finish(_ui.Release(e.X, e.Y));
                }

                return;
            }

            _inputCollector.OnMouseButton(e.Button, isDown: false);
        };
        MouseWheel += (_, e) =>
        {
            if (_ui is { IsMapOpen: true })
            {
                _ui.ZoomMap(-Math.Sign(e.Delta));
            }
            else if (_mouseCaptured)
            {
                _inputCollector.OnMouseWheel(e.Delta);
            }
        };
        MouseMove += (_, e) =>
        {
            if (_ui is { IsPlaying: false })
            {
                Cursor = _ui.Point(e.X, e.Y) ? _litPointer : _pointer;
                return;
            }

            if (_mouseCaptured)
            {
                // Windows gives the pointer free now and then, for instance when another window opens.
                HoldPointer();
            }
        };

        _renderer.Resize(ClientSize.Width, ClientSize.Height);
    }

    public OutpostSession Session => _session;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Audio.GameAudio? Audio { get; init; }

    protected override bool ShowWithoutActivation => _staysOutOfTheWay;

    public IRenderer Renderer => _renderer;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RawMouse.Listen(Handle);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == RawMouse.Message && _mouseCaptured && RawMouse.TryRead(m.LParam, out int right, out int down))
        {
            _inputCollector.OnMouseMoved(right, down);
        }

        base.WndProc(ref m);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _frameClock.Restart();
        _loopActive = true;

        if (_softwareFrameTimer is not null)
        {
            _softwareFrameTimer.Start();
        }
        else
        {
            Application.Idle += OnApplicationIdle;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _loopActive = false;
        Application.Idle -= OnApplicationIdle;
        _softwareFrameTimer?.Stop();
        base.OnFormClosing(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        // SetClientSizeCore invokes OnResize during construction before the renderer factory runs.
        if (_renderer is null)
        {
            return;
        }

        if (WindowState == FormWindowState.Minimized)
        {
            _renderer.Resize(0, 0);
            return;
        }

        _renderer.Resize(ClientSize.Width, ClientSize.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_renderer is null || WindowState == FormWindowState.Minimized)
        {
            return;
        }

        _renderer.Resize(ClientSize.Width, ClientSize.Height);
        RenderFrameState frame = BuildFrame();
        Listen(frame);
        _renderer.Render(frame);
        _presentToSurface?.Invoke(e.Graphics);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _loopActive = false;
            ReleaseMouse();
            Application.Idle -= OnApplicationIdle;
            _softwareFrameTimer?.Stop();
            _softwareFrameTimer?.Dispose();
            // A mission on its way still uses the renderer.
            _reading?.ContinueWith(_ => { }, TaskScheduler.Default).Wait();
            _renderer.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Reads a mission by the name of its folder, beside the game.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, LoadedMission>? ReadMission { get; init; }

    private Task<LoadedMission>? _reading;

    /// <summary>Reads the mission the menu asks for in the background, and shows it once it is there.</summary>
    private void FollowMission()
    {
        if (_ui is null || ReadMission is null || _renderer is not Engine.Graphics.DirectX12.DirectX12SceneRenderer renderer)
        {
            return;
        }

        if (_reading is null)
        {
            string wanted = _ui.WantedMission;
            _reading = wanted == _session.Level.Name ? null : Task.Run(() =>
            {
                LoadedMission mission = ReadMission(wanted);
                if (_loopActive)
                {
                    mission.Prepare(renderer);
                }

                return mission;
            });
        }
        else if (_reading.IsCompleted)
        {
            LoadedMission mission = _reading.GetAwaiter().GetResult();
            _reading = null;
            renderer.ShowPreparedScene();
            _session = mission.Session;
            _ui.Follow(_session);
            Audio?.Follow(_session);
            _frameClock.Restart();
        }
    }

    private void OnApplicationIdle(object? sender, EventArgs e)
    {
        // Drive DirectX 12 frames continuously while no Windows messages are queued;
        // DXGI SwapChain.Present paces the loop cleanly when VSync is enabled.
        while (_loopActive && !IsDisposed && !HasPendingWindowsMessages())
        {
            FollowMission();
            AdvanceSimulation();
            if (!_loopActive)
            {
                // The step closed the window, and with it went the renderer.
                return;
            }

            if (WindowState != FormWindowState.Minimized)
            {
                RenderFrameState frame = BuildFrame();
                Listen(frame);
                _renderer.Render(frame);
            }
            else
            {
                Audio?.Pause(true);
                // Avoid spinning CPU while minimized and skipping presentation.
                Thread.Sleep(16);
            }
        }
    }

    private void OnSoftwareFrameTick()
    {
        AdvanceSimulation();
        Invalidate();
    }

    private void AdvanceSimulation()
    {
        double elapsedSeconds = _frameClock.Elapsed.TotalSeconds;
        _frameClock.Restart();
        if (_ui is not { IsPlaying: false })
        {
            _timestepLoop.Advance(elapsedSeconds, _stepSimulationCallback);
        }

        if (_live?.IsAsked((float)elapsedSeconds) == true)
        {
            StartAgain();
        }
    }

    private RenderFrameState BuildFrame()
    {
        // Between two steps the picture moves on, and the mouse turns it right away.
        float part = (float)_timestepLoop.InterpolationAlpha;
        System.Numerics.Vector2 look = _inputCollector.PendingLook(_session.Combat?.Weapon.Aim ?? 0f, _session.Combat?.Weapon.IsScoped ?? false);
        if (_ui is null)
        {
            return _session.BuildRenderFrame(part, look);
        }

        RenderFrameState frame = _ui.BuildFrame(ClientSize.Width, ClientSize.Height, part, look);
        if (_mouseCaptured && !_ui.IsPlaying)
        {
            // The game is decided and shows its result.
            LetGo();
        }

        return frame;
    }

    /// <summary>Sounds the frame. Behind a menu everything holds its breath.</summary>
    private void Listen(in RenderFrameState frame)
    {
        Audio?.Pause(_ui is { IsPlaying: false });
        Audio?.Draw(frame.Camera, _ui is { HasMusic: true }, _ui?.TakeSound());
    }

    /// <summary>Forgets held keys and gives the pointer back.</summary>
    private void LetGo()
    {
        ReleaseMouse();
        // The time since the last step stays, or the picture would hop back as a menu opens.
        _inputCollector.Clear();
    }

    /// <summary>Takes hold of the mouse or gives it back, whatever the screen asks for now.</summary>
    private void FollowScreen()
    {
        if (_ui!.IsPlaying)
        {
            Cursor = _pointer;
            _inputCollector.Sensitivity = _settings?.Mouse ?? 1f;
            CaptureMouse();
        }
        else
        {
            LetGo();
        }
    }

    private void OnMenuKey(Keys key)
    {
        switch (key)
        {
            case Keys.Up or Keys.W:
                _ui!.Move(-1);
                break;
            case Keys.Down or Keys.S or Keys.Tab:
                _ui!.Move(1);
                break;
            case Keys.Left or Keys.A:
                _ui!.MoveAside(-1);
                break;
            case Keys.Right or Keys.D:
                _ui!.MoveAside(1);
                break;
            case Keys.Enter or Keys.Space:
                Finish(_ui!.Choose());
                break;
        }
    }

    private void Finish(MenuCommand chosen)
    {
        if (chosen == MenuCommand.Exit)
        {
            Close();
        }
        else if (chosen != MenuCommand.None)
        {
            FollowScreen();
        }
    }

    private void StartAgain()
    {
        _live!.NotePlace(_session);
        Environment.ExitCode = LiveRefresh.StartAgain;
        Close();
    }

    private void StepSimulation(float stepDeltaSeconds)
    {
        MovementInputState input = _inputCollector.ConsumeStepInput(_session.Combat?.Weapon.Aim ?? 0f, _session.Combat?.Weapon.IsScoped ?? false);
        if (_ui is { IsMapOpen: true })
        {
            // One hand holds the computer. Walking on is possible, shooting is not.
            input = input with { Fire = false, FirePressed = false, Aim = false, UsePressed = false, WeaponNumber = 0 };
        }

        _session.StepSimulation(input, stepDeltaSeconds);
    }

    private Point MiddleOfWindow => new(ClientSize.Width / 2, ClientSize.Height / 2);

    /// <summary>Hides the pointer and holds it in the window, so that turning never runs into the edge of the screen.</summary>
    private void CaptureMouse()
    {
        if (_mouseCaptured)
        {
            return;
        }

        _mouseCaptured = true;
        Cursor.Hide();
        HoldPointer();
    }

    private void ReleaseMouse()
    {
        if (_mouseCaptured)
        {
            _mouseCaptured = false;
            Cursor.Clip = Rectangle.Empty;
            Cursor.Show();
        }
    }

    /// <summary>Nails the pointer to the middle, so that a click never lands outside the window.</summary>
    private void HoldPointer() => Cursor.Clip = new Rectangle(PointToScreen(MiddleOfWindow), new Size(1, 1));

    private static bool HasPendingWindowsMessages() =>
        PeekMessage(out _, nint.Zero, 0, 0, PmNoRemove);

    private const uint PmNoRemove = 0x0000;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage
    {
        public nint Hwnd;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public Point Point;
    }

    // SPI_GETCLIENTAREAANIMATION: "Animation effects" in the settings of Windows.
    private const uint ReadsAnimations = 0x1042;

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool ReadSetting(uint action, uint size, out int value, uint change);

    /// <summary>Whether Windows is set to show animations.</summary>
    internal static bool ShowsAnimations => !ReadSetting(ReadsAnimations, 0, out int isOn, 0) || isOn != 0;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessage(
        out NativeMessage message,
        nint hwnd,
        uint filterMin,
        uint filterMax,
        uint removeFlags);
}
