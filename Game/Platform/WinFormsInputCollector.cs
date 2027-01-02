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
    // Through a telescope the same movement of the hand covers far less.
    private const float ScopeSpeed = 0.19f;
    private const int WheelNotch = 120;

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
    private bool _usePressed;
    private bool _grenadePressed;
    private bool _flashPressed;
    private bool _silencerPressed;
    private bool _jumpPressed;
    private bool _anyPressed;
    private int _weaponNumber;
    private int _wheel;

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

        _usePressed |= key == Keys.E;
        _grenadePressed |= key == Keys.G;
        _flashPressed |= key == Keys.F;
        _silencerPressed |= key == Keys.T;
        _jumpPressed |= key == Keys.Space;
        _anyPressed = true;

        if (key is >= Keys.D1 and <= Keys.D9)
        {
            _weaponNumber = key - Keys.D0;
        }
    }

    public void OnKeyUp(Keys key) => _heldKeys.Remove(key);

    public void OnMouseButton(MouseButtons button, bool isDown)
    {
        _anyPressed |= isDown;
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

    /// <summary>Adds a movement of the captured mouse in its own steps, right and down.</summary>
    public void OnMouseMoved(int right, int down) => _pendingMousePixels += new Vector2(right, down);

    /// <summary>How far the mouse will turn the view right and up in the next step, in radians.</summary>
    /// <param name="aim">How far the gun is up at the eye, from 0 to 1.</param>
    /// <param name="isScoped">Whether the view is through a telescope.</param>
    public Vector2 PendingLook(float aim, bool isScoped) => new Vector2(_pendingMousePixels.X, -_pendingMousePixels.Y)
        * (_config.MouseSensitivityRadiansPerPixel * Sensitivity * (isScoped ? ScopeSpeed : 1f - (AimSlowdown * aim)));

    /// <summary>Adds a turn of the wheel. Towards the player brings the next gun.</summary>
    public void OnMouseWheel(int delta) => _wheel -= delta;

    /// <summary>Clears all held keys and pending pointer deltas when the window loses focus.</summary>
    public void Clear()
    {
        _heldKeys.Clear();
        _crouchPressed = false;
        _pendingMousePixels = Vector2.Zero;
        _fireHeld = _firePressed = _aimHeld = _reloadPressed = _usePressed = _grenadePressed = _flashPressed = _silencerPressed = _jumpPressed = _anyPressed = false;
        _weaponNumber = _wheel = 0;
    }

    /// <summary>
    /// Samples current movement axes and consumes accumulated mouse movement and presses for one simulation step.
    /// The mouse turns the view more slowly behind the sights.
    /// </summary>
    /// <param name="aim">How far the gun is up at the eye, from 0 to 1.</param>
    /// <param name="isScoped">Whether the view is through a telescope.</param>
    public MovementInputState ConsumeStepInput(float aim = 0f, bool isScoped = false)
    {
        float strafe = ReadAxis(Keys.D, Keys.A);
        float forward = ReadAxis(Keys.W, Keys.S);
        float keyboardTurn = ReadAxis(Keys.Right, Keys.Left) * _config.KeyboardTurnSpeedRadiansPerStep;
        float keyboardPitch = ReadAxis(Keys.Up, Keys.Down) * _config.KeyboardTurnSpeedRadiansPerStep;
        Vector2 look = PendingLook(aim, isScoped);

        var input = new MovementInputState(new Vector2(strafe, forward), look.X + keyboardTurn)
        {
            PitchDeltaRadians = keyboardPitch + look.Y,
            Fire = _fireHeld,
            FirePressed = _firePressed,
            Aim = _aimHeld,
            Walk = _heldKeys.Contains(Keys.ShiftKey),
            Crouch = _heldKeys.Contains(Keys.C),
            CrouchPressed = _crouchPressed,
            ReloadPressed = _reloadPressed,
            UsePressed = _usePressed,
            GrenadePressed = _grenadePressed,
            FlashPressed = _flashPressed,
            SilencerPressed = _silencerPressed,
            JumpPressed = _jumpPressed,
            AnyPressed = _anyPressed,
            WeaponNumber = _weaponNumber,
            // Fine wheels send parts of a notch, which add up.
            WeaponSteps = _wheel / WheelNotch
        };
        _weaponNumber = 0;
        _wheel %= WheelNotch;
        _pendingMousePixels = Vector2.Zero;
        _firePressed = _reloadPressed = _crouchPressed = _usePressed = _grenadePressed = _flashPressed = _silencerPressed = _jumpPressed = _anyPressed = false;
        return input;
    }

    private float ReadAxis(Keys positiveKey, Keys negativeKey) =>
        (_heldKeys.Contains(positiveKey) ? 1f : 0f) - (_heldKeys.Contains(negativeKey) ? 1f : 0f);
}
