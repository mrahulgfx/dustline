using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Game.Configuration;

namespace Dustline.Game.Platform;

/// <summary>
/// Collects Windows Forms keyboard and mouse events and translates them into
/// platform-agnostic <see cref="MovementInputState"/> samples for the simulation loop.
/// </summary>
public sealed class WinFormsInputCollector
{
    private const float AimSlowdown = 0.476f;

    /// <summary>The player's own factor on the mouse speed.</summary>
    public float Sensitivity { get; set; } = 1f;

    private readonly InputConfig _config;
    private bool _crouchPressed;
    private readonly HashSet<Keys> _heldKeys = [];

    private Vector2 _pendingMousePixels;
    private bool _fireHeld;
    private bool _firePressed;
    private bool _aimHeld;
    private bool _reloadPressed;

    public WinFormsInputCollector(InputConfig config)
    {
        _config = config ?? throw new ArgumentNullException(nameof(config));
    }

    public void OnKeyDown(Keys key)
    {
        // Windows repeats a held key; only the first press counts.
        if (!_heldKeys.Add(key)) return;
        _crouchPressed |= key == Keys.C;
        if (key == Keys.R)
        {
            _reloadPressed = true;
        }
    }

    public void OnKeyUp(Keys key) => _heldKeys.Remove(key);

    public void OnMouseButton(MouseButtons button, bool isDown)
    {
        if (button == MouseButtons.Left)
        {
            _fireHeld = isDown;
            _firePressed |= isDown;
        }
        else if (button == MouseButtons.Right)
        {
            _aimHeld = isDown;
        }
    }

    /// <summary>Adds a movement of the captured mouse in pixels, right and down.</summary>
    public void OnMouseMoved(int right, int down) => _pendingMousePixels += new Vector2(right, down);

    /// <summary>Clears all held keys and pending pointer deltas when the window loses focus.</summary>
    public void Clear()
    {
        _heldKeys.Clear();
        _crouchPressed = false;
        _pendingMousePixels = Vector2.Zero;
        _fireHeld = _firePressed = _aimHeld = _reloadPressed = false;
    }

    /// <summary>
    /// Samples current movement axes and consumes accumulated mouse movement and presses for one simulation step.
    /// The mouse turns the view more slowly behind the sights.
    /// </summary>
    /// <param name="aim">How far the gun is up at the eye, from 0 to 1.</param>
    public MovementInputState ConsumeStepInput(float aim = 0f)
    {
        float strafe = ReadAxis(Keys.D, Keys.A);
        float forward = ReadAxis(Keys.W, Keys.S);
        float keyboardTurn = ReadAxis(Keys.Right, Keys.Left) * _config.KeyboardTurnSpeedRadiansPerStep;
        float keyboardPitch = ReadAxis(Keys.Up, Keys.Down) * _config.KeyboardTurnSpeedRadiansPerStep;
        Vector2 look = _pendingMousePixels * (_config.MouseSensitivityRadiansPerPixel * Sensitivity * (1f - (AimSlowdown * aim)));

        var input = new MovementInputState(new Vector2(strafe, forward), look.X + keyboardTurn)
        {
            PitchDeltaRadians = keyboardPitch - look.Y,
            Fire = _fireHeld,
            FirePressed = _firePressed,
            Aim = _aimHeld,
            Sprint = _heldKeys.Contains(Keys.ShiftKey),
            Crouch = _heldKeys.Contains(Keys.C),
            CrouchPressed = _crouchPressed,
            ReloadPressed = _reloadPressed
        };
        _pendingMousePixels = Vector2.Zero;
        _firePressed = _reloadPressed = _crouchPressed = false;
        return input;
    }

    private float ReadAxis(Keys positiveKey, Keys negativeKey) =>
        (_heldKeys.Contains(positiveKey) ? 1f : 0f) - (_heldKeys.Contains(negativeKey) ? 1f : 0f);
}
