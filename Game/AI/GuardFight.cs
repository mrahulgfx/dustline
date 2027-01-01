using System.Numerics;
using Dustline.Game.Characters.Soldiers;

namespace Dustline.Game.AI;

/// <summary>
/// How a guard fights: from cover to cover in turns with the others, down between bursts, up or a step aside to
/// fire, pinning the player's last place, reloading behind something and giving ground when hit.
/// </summary>
/// <remarks>Ported from the second half of <c>think</c> in <c>GameInRust/native/src/soldier.rs</c>, numbers included.</remarks>
public sealed class GuardFight
{
    private const float SightMeters = 60f;
    // The approved speed of the first mission. Never raise it.
    private const float RunMetersPerSecond = 3.1f;
    private const float StepOutMetersPerSecond = 1.5f;
    private const float WaryMetersPerSecond = 1.6f;
    private const float StrafeMetersPerSecond = 1.15f;
    private const float WaryMeters = 16f;
    private const float LosesSightAfterSeconds = 9f;
    private const float PinsForSeconds = 4.5f;
    private const float SecondsPerShot = 0.115f;
    // Farther away than this only chance hits, and at twice the distance nothing does.
    private const float AimsWellMeters = 26f;
    private const int MagazineShots = 18;
    private const float KickPerSecond = 7f;
    private const float WeakHealth = 40f;

    private enum Mode
    {
        Advance,

        /// <summary>Out in the open and shooting, until it is their turn to move.</summary>
        Hold,

        /// <summary>Running to a place, then fighting from it.</summary>
        Cover
    }

    private readonly Guard _guard;
    private Mode _mode;
    private float _modeSeconds;
    private bool _isSettled;
    private CoverFinder.Cover _cover;
    private float _flank;
    private float _strafe;
    private float _strafeSeconds;
    private float _untilShot;
    private int _burstLeft;
    private int _shots;
    private float _reloadLeft;
    private float _kick;
    private float _sightedSeconds;
    private float _unseenSeconds;
    private bool _wantsCover;
    private bool _hasPulledBack;

    internal GuardFight(Guard guard) => _guard = guard;

    /// <summary>In the middle of a burst.</summary>
    public bool IsFiring { get; private set; }

    public bool IsReloading => _reloadLeft > 0f;

    /// <summary>On the way to a place to fight from.</summary>
    public bool IsRunning => _mode == Mode.Cover && !_isSettled;

    /// <summary>Behind something and fighting from there.</summary>
    public bool IsInCover => _mode == Mode.Cover && _isSettled;

    /// <summary>The place they have taken, or null.</summary>
    internal Vector2? Taken => _mode == Mode.Cover ? _cover.Place : null;

    private Soldier Body => _guard.Body;

    internal void Reset()
    {
        _mode = Mode.Advance;
        _modeSeconds = _strafeSeconds = _untilShot = _reloadLeft = _kick = _sightedSeconds = _unseenSeconds = 0f;
        _isSettled = IsFiring = _wantsCover = _hasPulledBack = false;
        _burstLeft = 3;
        _shots = 0;
        _strafe = _guard.Number % 2 == 0 ? 1f : -1f;
        // Every third soldier swings wide to come at the player's side.
        _flank = _guard.Number % 3 == 2 ? _strafe : 0f;
    }

    internal void Begin()
    {
        _unseenSeconds = 0f;
        _untilShot = MathF.Max(_untilShot, 0.6f);
    }

    /// <summary>The body reels for a while. After it they need a moment more.</summary>
    internal void OnHurt(GuardSquad squad)
    {
        IsFiring = false;
        _untilShot = MathF.Max(_untilShot, 0f) + 0.4f;
        _wantsCover |= squad.Roll() < 0.7f;
        if (Body.Health < WeakHealth && !_hasPulledBack)
        {
            _wantsCover = _hasPulledBack = true;
            _flank = 0f;
        }
    }

    /// <summary>A bullet close by makes them duck and think of cover.</summary>
    internal void OnNearMiss(GuardSquad squad)
    {
        Body.Startle(0.6f);
        _untilShot = MathF.Max(_untilShot, 0.6f);
        _wantsCover |= squad.Roll() < 0.5f;
    }

    internal void Update(GuardSquad squad, float deltaSeconds)
    {
        Vector3 eye = Body.Feet + new Vector3(0f, 1.4f, 0f);
        Vector3 to = squad.PlayerEye - eye;
        float distance = to.Length();
        bool isVisible = distance < SightMeters && squad.World.IsLineClear(Body.Eye, squad.PlayerEye);
        Notice(squad, isVisible, deltaSeconds);
        if (_guard.Hunts && _unseenSeconds > PinsForSeconds)
        {
            // Those of a wave know where to go, once they are done firing at the last place.
            _guard.Goal = squad.PlayerEye;
        }
        else if (_unseenSeconds > LosesSightAfterSeconds)
        {
            Reset();
            _guard.LoseSight();
            Body.Act(default, deltaSeconds, squad.World);
            return;
        }

        _kick = MathF.Max(0f, _kick - (deltaSeconds * KickPerSecond));
        _reloadLeft = MathF.Max(0f, _reloadLeft - deltaSeconds);
        _modeSeconds -= deltaSeconds;
        if (_wantsCover && _mode != Mode.Cover)
        {
            if (TakeCover(squad, isForward: false))
            {
                _guard.Audio.IfQuiet("say_cover0", 0.3f);
            }
        }

        _wantsCover = false;
        if (IsInCover && _untilShot > 0.8f && distance > 5f && isVisible && !CoverFinder.Hides(squad, _cover.Place))
        {
            // The player has got round it: find another.
            _wantsCover = true;
            _mode = Mode.Hold;
        }

        bool isCovered = IsInCover;
        // They keep firing at the spot where the player went out of sight.
        bool pins = !isVisible && _unseenSeconds < PinsForSeconds && distance > 7f && _sightedSeconds > 0f && (isCovered || _mode == Mode.Hold);
        bool isDown = isCovered && (_untilShot > 0.8f || IsReloading);
        Vector2? step = Move(squad, to / distance, distance, isVisible, isCovered, isDown, pins, out bool isWary, deltaSeconds)
            ?? Body.Halt(deltaSeconds, squad.World);

        Vector3 spot = isVisible ? squad.PlayerEye : _guard.Goal with { Y = squad.World.GroundHeight(Flat(_guard.Goal)) + 1.3f };
        distance = Vector3.Distance(spot, eye);
        Vector3 ahead = distance > 0.01f ? (spot - eye) / distance : Vector3.UnitZ;
        bool isTracking = (isVisible || pins) && !IsRunning;
        Vector2? heading = isTracking ? Flat(ahead) : step ?? (distance > 1.8f ? Flat(ahead) : null);
        if (heading is Vector2 way)
        {
            Body.TurnTowards(MathF.Atan2(way.X, way.Y), deltaSeconds);
        }

        bool isReady = isTracking && !isDown && MathF.Cos(MathF.Atan2(ahead.X, ahead.Z) - Body.YawRadians) > 0.995f;
        Body.Act(new SoldierMotion
        {
            AimPitchRadians = isReady ? -MathF.Asin(Math.Clamp(ahead.Y, -1f, 1f)) : isWary ? 0.05f : null,
            Crouch = isDown && Vector2.Distance(Body.Position, _cover.Place) < 0.6f,
            Kick = _kick,
            ReloadLeft = _reloadLeft
        }, deltaSeconds, squad.World);
        Shoot(squad, spot, distance, isVisible, isReady, isCovered, isDown, deltaSeconds);
    }

    private void Notice(GuardSquad squad, bool isVisible, float deltaSeconds)
    {
        if (!isVisible)
        {
            _sightedSeconds = MathF.Max(0f, _sightedSeconds - (deltaSeconds * 0.7f));
            _unseenSeconds += deltaSeconds;
            return;
        }

        if (_sightedSeconds == 0f)
        {
            // A moment to take in what they see and bring the rifle up.
            _untilShot = MathF.Max(_untilShot, (0.55f / squad.Sharpness) + (squad.Roll() * 0.3f));
        }

        _sightedSeconds += deltaSeconds;
        _unseenSeconds = 0f;
        _guard.Goal = squad.PlayerEye;
    }

    private bool TakeCover(GuardSquad squad, bool isForward)
    {
        if (CoverFinder.Find(squad, Body.Position, _flank, isForward) is not CoverFinder.Cover cover)
        {
            return false;
        }

        RunTo(cover);
        return true;
    }

    private void RunTo(CoverFinder.Cover cover)
    {
        _cover = cover;
        _mode = Mode.Cover;
        _modeSeconds = 9.5f;
        _isSettled = false;
    }

    private Vector2? Move(GuardSquad squad, Vector3 ahead, float distance, bool isVisible, bool isCovered, bool isDown, bool pins,
        out bool isWary, float deltaSeconds)
    {
        isWary = false;
        Vector2? Walk(Vector2 goal, float speed) => Body.Walk(goal, speed, deltaSeconds, squad.World, squad.Grid);

        if (IsRunning)
        {
            Vector2? step = Walk(_cover.Place, RunMetersPerSecond);
            if (step is null)
            {
                _isSettled = true;
                _modeSeconds = 4f + (squad.Roll() * 3f);
            }
            else if (_modeSeconds <= 0f)
            {
                _mode = Mode.Advance;
            }

            return step;
        }

        if (isCovered)
        {
            if (distance < 5f && isVisible)
            {
                // Found out: no use hiding any more.
                _mode = Mode.Hold;
                _modeSeconds = 2f;
                return null;
            }

            if (_modeSeconds <= 0f && !IsReloading && !IsFiring)
            {
                _mode = Mode.Advance;
                return null;
            }

            return Walk(isDown ? _cover.Place : _cover.Peek, StepOutMetersPerSecond);
        }

        if (isVisible)
        {
            return MoveInSight(squad, ahead, distance, deltaSeconds);
        }

        if (pins && _modeSeconds > -2f)
        {
            return null;
        }

        _mode = Mode.Advance;
        // Out of sight they come closer. Each has a place of their own round the last known one.
        Vector2 known = Flat(_guard.Goal);
        (float sin, float cos) = MathF.SinCos(_guard.Number * 2.4f);
        Vector2 round = known + (new Vector2(cos, sin) * (2f + (_guard.Number % 3)));
        Vector2 own = squad.Grid.HasClearWalk(known, round) ? round : squad.Grid.FindFree(known);
        Vector2 wide = known + (new Vector2(-ahead.Z, ahead.X) * _flank * 7f);
        bool goesWide = _flank != 0f && distance > 9f && !squad.Grid.IsBlocked(wide);
        Vector2 goal = goesWide ? wide : own;
        // Rifle up, slowly round the last corners.
        isWary = distance < WaryMeters;
        Vector2? way = Vector2.Distance(Body.Position, goal) > 0.8f ? Walk(goal, isWary ? WaryMetersPerSecond : RunMetersPerSecond) : null;
        if (way is null && goesWide)
        {
            // No way round on that side.
            _flank = 0f;
        }

        return way;
    }

    private Vector2? MoveInSight(GuardSquad squad, Vector3 ahead, float distance, float deltaSeconds)
    {
        if (_mode == Mode.Advance)
        {
            // Their turn: on to the next cover, or a short rush where there is none. Otherwise they shoot from here.
            if (distance > 8f && squad.MayRun)
            {
                if (!TakeCover(squad, isForward: true))
                {
                    Vector2 spot = squad.FindRush(Body.Position);
                    RunTo(new CoverFinder.Cover(spot, spot));
                }
            }
            else
            {
                _mode = Mode.Hold;
                _modeSeconds = 1.5f + (squad.Roll() * 1.5f);
            }
        }
        else if (_modeSeconds <= 0f && !IsFiring)
        {
            _mode = Mode.Advance;
        }

        // Close in, they take a few steps to a side now and then, so as not to be an easy target.
        _strafeSeconds -= deltaSeconds;
        if (_strafeSeconds <= 0f)
        {
            _strafe = squad.Roll() < 0.4f ? -_strafe : _strafe;
            _strafeSeconds = 2.4f + (squad.Roll() * 2f);
        }

        // Too close, they give ground as well.
        float back = Math.Clamp(5f - distance, 0f, 1.2f);
        float aside = _strafeSeconds < 1.1f ? _strafe : 0f;
        if (_mode != Mode.Hold || distance >= 15f || IsFiring || IsReloading || (aside == 0f && back == 0f))
        {
            return null;
        }

        Vector2 velocity = ((new Vector2(-ahead.Z, ahead.X) * aside) - (Flat(ahead) * back)) * StrafeMetersPerSecond;
        Vector2? step = Body.Move(velocity, deltaSeconds, squad.World);
        if (step is null && aside != 0f)
        {
            // Something is in the way there: next time the other side.
            _strafe = -_strafe;
            _strafeSeconds = 2.4f + (squad.Roll() * 2f);
        }

        return step;
    }

    private void Shoot(GuardSquad squad, Vector3 spot, float distance, bool isVisible, bool isReady, bool isCovered, bool isDown, float deltaSeconds)
    {
        _untilShot -= deltaSeconds;
        if (isDown)
        {
            return;
        }

        if (!isReady || IsReloading)
        {
            IsFiring = false;
            _untilShot = MathF.Max(_untilShot, isCovered ? 0.4f : 0.7f);
            return;
        }

        if (_untilShot > 0f || !squad.HasClearShot(_guard, Body.Muzzle, spot, isVisible))
        {
            return;
        }

        if (!IsFiring && !squad.MayFire)
        {
            _untilShot = 0.25f + (squad.Roll() * 0.5f);
            return;
        }

        // Bursts of three to five.
        if (_burstLeft > 1)
        {
            _burstLeft--;
            IsFiring = true;
            // What is left of the step counts, or the rifle would fire slower than it does.
            _untilShot = MathF.Max(_untilShot, -deltaSeconds) + SecondsPerShot;
        }
        else
        {
            IsFiring = false;
            _burstLeft = 3 + (int)(squad.Roll() * 3f);
            _untilShot = 1.25f + (squad.Roll() * 0.9f);
        }

        _kick = 1f;
        if (++_shots == MagazineShots)
        {
            // After a few bursts they reload, often from behind something.
            _shots = 0;
            IsFiring = false;
            _reloadLeft = SoldierRig.ReloadSeconds;
            _guard.Audio.Queue("say_reload0", 0.2f);
            _wantsCover |= squad.Roll() < 0.6f;
        }

        float chance = 0.07f * Math.Clamp(2f - (distance / AimsWellMeters), 0f, 1f);
        float odds = MathF.Max(chance, 0.46f - (distance * 0.014f)) * squad.Sharpness * MathF.Min(1f, 0.3f + (_sightedSeconds * 0.5f));
        squad.Fire(Body.Muzzle, spot, isVisible && squad.Roll() < MathF.Min(0.95f, odds));
    }

    private static Vector2 Flat(Vector3 point) => new(point.X, point.Z);
}
