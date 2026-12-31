using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Dustline.Engine.Core;

namespace Dustline.Editor;

/// <summary>
/// The editor: looks at the player's hands on a gun, or at any character, without playing. Everything can be stopped
/// and gone through by hand; palms and fingers can be moved; Save writes the weapon files the game reads.
/// </summary>
/// <remarks>
/// Works like the Rust game's editor, <c>GameInRust/native/src/calibrate.rs</c>, keys included: arrows choose and change
/// (Shift ten times as much), F5 saves, F6 compares, F7 bones, F8 stops, a full stop goes one frame on, F9 undoes, F10
/// reads the models again.
/// </remarks>
public sealed class EditorWindow : Form
{
    private const int PanelWidth = 400;
    private const float StepSeconds = 1f / 60f;
    private static readonly string[] Fingers = ["thumb", "index", "middle", "ring", "little"];
    private static readonly Color Amber = Color.FromArgb(255, 190, 80);

    private sealed record Row(string Name, Func<string> Value, Action<int, float> Change, Func<bool>? IsShown = null);

    private readonly string _assets;
    private readonly string _backups = Path.Combine(Path.GetTempPath(), "Dustline-Editor");
    private readonly Control _surface = new() { Dock = DockStyle.Fill, BackColor = Color.Black };
    private readonly Label _note = new() { Dock = DockStyle.Fill, ForeColor = Color.FromArgb(191, 204, 209), Margin = new Padding(6, 10, 6, 0) };
    private readonly System.Windows.Forms.Timer _clock = new() { Interval = 15 };
    private readonly Stopwatch _time = Stopwatch.StartNew();
    private readonly List<(Row Row, Control[] Controls, PanelButton Name, Label Value)> _lines = [];
    private readonly List<(PanelButton Button, Func<bool> IsOn)> _switches = [];
    private readonly HashSet<Keys> _held = [];
    private readonly string[] _guns;

    private Studio? _studio;
    private bool _third;
    private int _gun;
    private int _hold;
    private int _finger;
    private int _row;
    private float _speed = 1f;
    private float _owed;
    private bool _stopped;
    private bool _bones;
    private string _said = string.Empty;
    private Point _mouse;

    /// <param name="assets">The project's Assets folder.</param>
    public EditorWindow(string assets)
    {
        _assets = assets;
        _guns = [.. Directory.GetFiles(Path.Combine(assets, "Data", "Weapons"), "*.json").Select(path => Path.GetFileNameWithoutExtension(path)!)
            .Where(name => !name.EndsWith("-grip", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        Text = "Dustline Editor";
        ClientSize = new Size(1500, 800);
        MinimumSize = new Size(1000, 780);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(22, 26, 28);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9.5f);
        KeyPreview = true;
        Controls.Add(_surface);
        Controls.Add(BuildPanel());

        _surface.MouseDown += (_, e) => _mouse = e.Location;
        _surface.MouseMove += (_, e) => Look(e);
        _surface.Resize += (_, _) => _studio?.Renderer.Resize(_surface.ClientSize.Width, _surface.ClientSize.Height);
        MouseWheel += (_, e) =>
        {
            if (_studio is not null)
            {
                _studio.Characters.Distance = Math.Clamp(_studio.Characters.Distance * (1f - (0.1f * e.Delta / 120f)), 0.35f, 9f);
            }
        };
        Deactivate += (_, _) => _held.Clear();
        KeyUp += (_, e) => _held.Remove(e.KeyCode);
        _clock.Tick += (_, _) => Tick();
        Shown += (_, _) =>
        {
            Open();
            _clock.Start();
        };
    }

    /// <summary>What is loaded, for checks.</summary>
    public Studio? Studio => _studio;

    private Bench Current => _third ? _studio!.Characters : _studio!.Hands;

    private Hold Chosen => (_third ? _studio!.Grip.Holds : _studio!.Gun.Holds)[_hold];

    /// <summary>Handles a key as if it were pressed. Returns whether it means anything here.</summary>
    public bool Press(Keys key, bool isShift = false)
    {
        int by = key is Keys.Right or Keys.Down ? 1 : -1;
        switch (key)
        {
            case Keys.Up or Keys.Down:
                do
                {
                    _row = (_row + by + _lines.Count) % _lines.Count;
                }
                while (_lines[_row].Row.IsShown?.Invoke() == false);
                break;
            case Keys.Left or Keys.Right: Change(_row, by, isShift); break;
            case Keys.F5: Save(); break;
            case Keys.F6: Compare(); break;
            case Keys.F7: _bones = !_bones; break;
            case Keys.F8: _stopped = !_stopped; break;
            case Keys.OemPeriod: NextFrame(); break;
            case Keys.F9: Undo(); break;
            case Keys.F10: Open(); break;
            default: return false;
        }

        Tell();
        return true;
    }

    /// <summary>Chooses the player's hands or the characters.</summary>
    public void ChooseTab(bool third)
    {
        (_third, _hold, _said) = (third, 0, string.Empty);
        _row = _lines.FindIndex(line => line.Row.IsShown?.Invoke() ?? true);
        Current.GoTo(1);
        Tell();
    }

    // Arrow keys would otherwise move the focus and never reach the panel.
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_studio is not null && Press(keyData & Keys.KeyCode, keyData.HasFlag(Keys.Shift)))
        {
            return true;
        }

        _held.Add(keyData & Keys.KeyCode);
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _clock.Dispose();
            _studio?.Dispose();
        }

        base.Dispose(disposing);
    }

    private List<Row> Rows()
    {
        static string Number(float value) => value.ToString("0.#", CultureInfo.CurrentCulture);
        static int Round(int value, int by, int count) => (value + by + count) % count;
        bool Third() => _third;
        bool HasGun() => !_third || _studio?.Characters.Unarmed != true;
        bool First() => !_third;

        List<Row> rows =
        [
            new("Gun", () => _guns[_gun], (by, _) =>
            {
                int next = Round(_gun, by, _guns.Length);
                if (next != _gun)
                {
                    _gun = next;
                    Open();
                }
            }, First),
            new("Character", () => _studio!.People[_studio.Characters.Person], (by, _) =>
                _studio!.Characters.Person = Round(_studio.Characters.Person, by, _studio.People.Count), Third),
            new("Equipment", () => _studio!.Characters.Unarmed ? "Empty hands" : "Rifle", (_, _) =>
            {
                PersonBench bench = _studio!.Characters;
                bench.Unarmed = !bench.Unarmed;
                if (bench.Unarmed && bench.Doing is 1 or 3) bench.Doing = 0;
            }, Third),
            new("Does", () => _studio!.Characters.ActionName, (by, _) =>
            {
                PersonBench bench = _studio!.Characters;
                do
                {
                    bench.Doing = Round(bench.Doing, by, PersonBench.Doings.Length);
                }
                while (bench.Unarmed && bench.Doing is 1 or 3);
                Current.Begin();
            }, Third),
            new("Action", () => HandBench.Actions[_studio!.Hands.Action], (by, _) =>
            {
                _studio!.Hands.Action = Round(_studio.Hands.Action, by, HandBench.Actions.Length);
                Current.Begin();
            }, First),
            new("Moment %", () => Number(MathF.Round(100f * Current.Frame / Current.Length)), (_, much) =>
            {
                _stopped = true;
                float part = ((float)Current.Frame / Current.Length) + (much * 0.01f);
                Current.GoTo((int)MathF.Round((part - MathF.Floor(part)) * Current.Length));
            }),
            new("Hold", () => Chosen.Label, (by, _) => _hold = Round(_hold, by, 3), HasGun)
        ];
        string[] offsets = ["Move X mm", "Move Y mm", "Move Z mm", "Turn X", "Turn Y", "Turn Z"];
        rows.AddRange(offsets.Select((name, i) => new Row(name, () => Number(Chosen.Offset[i]), (_, much) => Chosen.Offset[i] += much, HasGun)));
        rows.Add(new Row("Finger", () => Fingers[_finger], (by, _) => _finger = Round(_finger, by, Fingers.Length), HasGun));
        string[] bends = ["Spread", "Bend 1", "Bend 2", "Bend 3", "Roll"];
        rows.AddRange(bends.Select((name, i) => new Row(name, () => Number(Chosen.Fingers[_finger][i]), (_, much) => Chosen.Fingers[_finger][i] += much, HasGun)));
        rows.Add(new Row("Speed %", () => Number(_speed * 100f), (_, much) => _speed = Math.Clamp(_speed + (much * 0.05f), 0.05f, 1f)));
        return rows;
    }

    private Control BuildPanel()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Left, Width = PanelWidth, ColumnCount = 6, Padding = new Padding(12), AutoScroll = true
        };
        // Two columns of three share the width: a name takes two, a value two, and the small buttons one each.
        foreach (float share in (ReadOnlySpan<float>)[20f, 16f, 10f, 22f, 22f, 10f])
        {
            panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, share));
        }

        void AddRow(float height, params (Control Control, int Columns)[] controls)
        {
            int row = panel.RowCount++;
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            int column = 0;
            foreach ((Control control, int columns) in controls)
            {
                panel.Controls.Add(control, column, row);
                panel.SetColumnSpan(control, columns);
                column += columns;
            }
        }

        PanelButton Switch(string words, Action press, Func<bool> isOn)
        {
            var button = new PanelButton(words, press);
            _switches.Add((button, isOn));
            return button;
        }

        panel.RowCount = 0;
        AddRow(40, (Switch("Hands and guns", () => ChooseTab(false), () => !_third), 3), (Switch("Characters", () => ChooseTab(true), () => _third), 3));
        foreach (Row row in Rows())
        {
            int index = _lines.Count;
            var name = new PanelButton(row.Name, () => _row = index) { TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(4, 0, 0, 0) };
            var less = new PanelButton("-", () => Change(index, -1), repeats: true) { AccessibleName = $"{row.Name} less" };
            var value = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Amber };
            var more = new PanelButton("+", () => Change(index, 1), repeats: true) { AccessibleName = $"{row.Name} more" };
            AddRow(29, (name, 2), (less, 1), (value, 2), (more, 1));
            _lines.Add((row, [name, less, value, more], name, value));
        }

        AddRow(38, (Switch("Stop / go", () => Press(Keys.F8), () => _stopped), 2), (new PanelButton("One frame", NextFrame, repeats: true), 2),
            (Switch("Bones", () => Press(Keys.F7), () => _bones), 2));
        AddRow(38, (new PanelButton("Save", Save), 2), (new PanelButton("Undo all", Undo), 2), (new PanelButton("Reload model", Open), 2));
        AddRow(110, (_note, 6));
        return panel;
    }

    private void Change(int row, int by) => Change(row, by, ModifierKeys.HasFlag(Keys.Shift));

    private void Change(int row, int by, bool isShift)
    {
        if (_studio is null)
        {
            return;
        }

        (_row, _said) = (row, string.Empty);
        _lines[row].Row.Change(by, by * (isShift ? 10f : 1f));
        // Shows the same moment again, now with the change.
        if (_studio is not null && _lines[row].Row.Name != "Speed %")
        {
            Current.GoTo(Current.Frame);
        }
    }

    /// <summary>Reads files and models, now or again.</summary>
    private void Open()
    {
        (int person, int doing, int action) = (_studio?.Characters.Person ?? 0, _studio?.Characters.Doing ?? 0, _studio?.Hands.Action ?? 0);
        bool unarmed = _studio?.Characters.Unarmed ?? false;
        bool isAgain = _studio is not null;
        _studio?.Dispose();
        _studio = null;
        UseWaitCursor = true;
        try
        {
            _studio = new Studio(_assets, _surface.Handle, _surface.ClientSize.Width, _surface.ClientSize.Height, _guns[_gun]);
            _studio.Characters.Person = Math.Min(person, _studio.People.Count - 1);
            _studio.Characters.Doing = doing;
            _studio.Characters.Unarmed = unarmed;
            _studio.Hands.Action = action;
            _studio.Characters.GoTo(1);
            _studio.Hands.GoTo(1);
            _said = isAgain ? "Read the files and models again." : string.Empty;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ConfigurationValidationException)
        {
            _said = exception.Message;
        }
        finally
        {
            UseWaitCursor = false;
        }

        Tell();
    }

    private void Save()
    {
        try
        {
            _studio!.Gun.Save(_backups);
            _studio.Grip.Save(_backups);
            _said = "Saved.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ConfigurationValidationException)
        {
            _said = $"Could not be saved. {exception.Message}";
        }
    }

    private void Undo()
    {
        _studio!.Gun.Undo();
        _studio.Grip.Undo();
        Current.GoTo(Current.Frame);
        _said = "Back to what was saved.";
    }

    private void Compare()
    {
        _studio!.ShowsSaved = !_studio.ShowsSaved;
        Current.GoTo(Current.Frame);
    }

    private void NextFrame()
    {
        _stopped = true;
        Current.Step();
    }

    /// <summary>The right button goes round a character, the middle one moves up and down, or looks round from the player's eyes.</summary>
    private void Look(MouseEventArgs e)
    {
        (int x, int y) = (e.X - _mouse.X, e.Y - _mouse.Y);
        _mouse = e.Location;
        if (_studio is not Studio studio)
        {
            return;
        }

        if (!_third)
        {
            if (e.Button == MouseButtons.Middle)
            {
                studio.Hands.Look(x * 0.002f, -y * 0.002f);
                studio.Hands.GoTo(studio.Hands.Frame);
            }
        }
        else if (e.Button == MouseButtons.Right)
        {
            studio.Characters.Turn -= x * 0.006f;
            studio.Characters.Tilt = Math.Clamp(studio.Characters.Tilt + (y * 0.005f), -0.4f, 1.4f);
        }
        else if (e.Button == MouseButtons.Middle)
        {
            studio.Characters.Height = Math.Clamp(studio.Characters.Height + (y * 0.002f), 0.05f, 1.9f);
        }
    }

    private void Tick()
    {
        float passed = MathF.Min(0.1f, (float)_time.Elapsed.TotalSeconds);
        _time.Restart();
        if (_studio is not Studio studio)
        {
            return;
        }

        float Axis(Keys less, Keys more) => (_held.Contains(more) ? 1f : 0f) - (_held.Contains(less) ? 1f : 0f);
        studio.Hands.Walk = new Vector2(Axis(Keys.A, Keys.D), Axis(Keys.S, Keys.W));
        _owed = _stopped ? 0f : _owed + (passed * _speed);
        for (; _owed >= StepSeconds; _owed -= StepSeconds)
        {
            Current.Step();
        }

        Tell();
        if (WindowState != FormWindowState.Minimized && _surface.ClientSize.Height > 0)
        {
            studio.Renderer.Render(studio.Compose(Current, _bones, (float)_surface.ClientSize.Width / _surface.ClientSize.Height));
        }
    }

    private void Tell()
    {
        foreach (var (button, isOn) in _switches)
        {
            button.Show(isOn());
        }

        if (_studio is not Studio studio)
        {
            _note.Text = _said;
            return;
        }

        for (int i = 0; i < _lines.Count; i++)
        {
            var (row, controls, name, value) = _lines[i];
            bool isShown = row.IsShown?.Invoke() ?? true;
            if (controls[0].Visible != isShown)
            {
                var panel = (TableLayoutPanel)name.Parent!;
                panel.RowStyles[panel.GetRow(name)].Height = isShown ? 29 : 0;
                Array.ForEach(controls, control => control.Visible = isShown);
            }

            name.Show(i == _row);
            value.Text = isShown ? row.Value() : string.Empty;
        }

        (float left, float right) = Current.GripErrors;
        string help = _third ? "Right button turns, wheel zooms, middle button up and down" : "W A S D walk, middle button looks round";
        string state = studio.ShowsSaved ? "  Hands as before." : _stopped ? "  Stopped." : string.Empty;
        string contact = _third && studio.Characters.Unarmed ? "Empty hands" :
            $"Hands off by: left {left * 1000f:0.0} mm, right {right * 1000f:0.0} mm";
        _note.Text = $"{help}\n{contact}{state}\n{_said}";
    }
}
