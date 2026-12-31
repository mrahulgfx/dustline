namespace Dustline.Editor;

/// <summary>A flat button that repeats while it is held and never takes the arrow keys away from the panel.</summary>
internal sealed class PanelButton : Label
{
    private static readonly Color Idle = Color.FromArgb(40, 45, 48);
    private static readonly Color Hovered = Color.FromArgb(70, 76, 80);
    private static readonly Color On = Color.FromArgb(122, 88, 24);

    private readonly System.Windows.Forms.Timer _repeat = new();
    private bool _isHovered;
    private bool _isOn;

    /// <param name="words">What it says.</param>
    /// <param name="press">What it does.</param>
    /// <param name="repeats">Whether holding it down does it again and again.</param>
    public PanelButton(string words, Action press, bool repeats = false)
    {
        Text = words;
        TextAlign = ContentAlignment.MiddleCenter;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PushButton;
        AccessibleName = words;
        Dock = DockStyle.Fill;
        Margin = new Padding(2);
        MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                press();
                _repeat.Interval = 350;
                _repeat.Enabled = repeats;
            }
        };
        MouseUp += (_, _) => _repeat.Stop();
        MouseEnter += (_, _) => Colour(isHovered: true, _isOn);
        MouseLeave += (_, _) => Colour(isHovered: false, _isOn);
        _repeat.Tick += (_, _) =>
        {
            _repeat.Interval = 50;
            press();
        };
        Colour(false, false);
    }

    public void Show(bool isOn)
    {
        if (isOn != _isOn)
        {
            Colour(_isHovered, isOn);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _repeat.Dispose();
        }

        base.Dispose(disposing);
    }

    private void Colour(bool isHovered, bool isOn)
    {
        (_isHovered, _isOn) = (isHovered, isOn);
        BackColor = isOn ? On : isHovered ? Hovered : Idle;
    }
}
