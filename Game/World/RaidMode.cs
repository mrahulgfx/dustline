using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Mathematics;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Game.AI;

namespace Dustline.Game.World;

/// <summary>The raid on the outpost: which step is due, what the player can do for it, and who comes at the end.</summary>
/// <remarks>Rules and numbers follow <c>GameInRust/native/src/story.rs</c> and <c>game.rs</c>.</remarks>
public sealed class RaidMode
{
    private const float LooksStraight = 0.985f;
    // The crates are solid, so the view only has to get this close to them.
    private const float SeenWithinMeters = 3.5f;
    private const float FirstAttackSeconds = 6f;
    private const float NextAttackSeconds = 24f;
    private const int Attacks = 2;
    private const int AttackersAtOnce = 4;
    private const float RadioBreathSeconds = 0.8f;

    private readonly OutpostSession _session;
    private readonly GuardSquad _squad;
    private readonly RaidPlan _plan;
    private readonly Vector2[]? _reinforcements;
    private readonly SetPieces? _pieces;
    private float _held;
    private float _standSeconds;
    private int _attacks;
    private float? _fuse;
    private bool _hasBlown;
    private float _beep;
    private Vector3 _charge;
    private RaidPlan.RadioLine[] _radio = [];
    private int _line = -1;
    private float? _work;
    private float _typing;
    private float _lineSeconds;

    private const float LeansInSeconds = 0.55f;

    internal RaidMode(OutpostSession session, GuardSquad squad, RaidPlan plan, SetPieces? pieces)
    {
        _session = session;
        _squad = squad;
        _plan = plan;
        _reinforcements = plan.Reinforcements.Length > 0 ? [.. plan.Reinforcements.Select(place => new Vector2(place[0], place[1]))] : null;
        _pieces = pieces;
        Tell(plan.Radio);
    }

    /// <summary>How many steps are done.</summary>
    public int StepNumber { get; private set; }

    public int StepCount => _plan.Steps.Length;

    /// <summary>The step that is due, or null once all are done.</summary>
    public RaidPlan.Step? Current => IsWon ? null : _plan.Steps[StepNumber];

    public bool IsWon => StepNumber >= _plan.Steps.Length;

    /// <summary>What the E key does here and now, or nothing.</summary>
    public string Prompt { get; private set; } = "";

    /// <summary>What is said while a charge burns.</summary>
    public string Note { get; private set; } = "";

    public bool IsTruckWrecked { get; private set; }

    /// <summary>How far the work at a computer is, from 0 to 1, or null. Until it is done the hands are on the keys.</summary>
    public float? Work => _work is float seconds && Current is RaidPlan.Step step ? Math.Clamp((seconds - LeansInSeconds) / step.Seconds, 0f, 1f) : null;

    /// <summary>How near the eyes are to its screen, from 0 to 1.</summary>
    internal float AtScreen => _work is float seconds && Current is RaidPlan.Step step
        ? EnvironmentMeshBuilder.SmoothStep(seconds, 0f, LeansInSeconds) * (1f - EnvironmentMeshBuilder.SmoothStep(seconds, step.Seconds + LeansInSeconds, step.Seconds + (2f * LeansInSeconds)))
        : 0f;

    /// <summary>Whole seconds left at the helicopter, or 0 in any other step.</summary>
    public int SecondsLeft => Current is { Goal: RaidGoal.Hold } step ? (int)MathF.Ceiling(step.Seconds - _held) : 0;

    /// <summary>Who speaks over the radio, or null.</summary>
    public RaidPlan.RadioLine? Speaking => _line >= 0 && _line < _radio.Length ? _radio[_line] : null;

    /// <summary>What is written large across the picture, the line below it, and how long it still stays.</summary>
    public (string Title, string Line, float SecondsLeft) Banner { get; private set; } = ("", "", 0f);

    /// <summary>Whether the player has yet to get to the place of the step.</summary>
    public bool IsAway => Current is RaidPlan.Step step && Prompt.Length == 0 && Note.Length == 0
        && Vector2.Distance(_session.Player.Position, step.Place) > (step.Goal == RaidGoal.Hold ? step.RadiusMeters : 4f);

    internal void Update(in MovementInputState input, float deltaSeconds)
    {
        Banner = Banner with { SecondsLeft = MathF.Max(0f, Banner.SecondsLeft - deltaSeconds) };
        UpdateRadio(deltaSeconds);
        UpdateCharge(deltaSeconds);
        if (Current is not RaidPlan.Step step)
        {
            return;
        }

        bool isThere = step.Goal == RaidGoal.Photograph ? IsInView(step) : Vector2.Distance(_session.Player.Position, step.Place) <= step.RadiusMeters;
        Prompt = isThere && _fuse is null && _work is null ? step.Prompt : "";
        bool isDone = step.Goal switch
        {
            RaidGoal.Reach => isThere,
            RaidGoal.Supply => _session.Crates is { Opened: > 0 },
            RaidGoal.Throw => _session.Grenades is { Used: > 0 },
            RaidGoal.Clear => IsClear(step),
            RaidGoal.Hold => Hold(step, isThere, deltaSeconds),
            RaidGoal.Destroy => Destroy(step, isThere && input.UsePressed),
            RaidGoal.Computer => Type(step, isThere && input.UsePressed, deltaSeconds),
            _ => isThere && input.UsePressed
        };
        if (isDone)
        {
            Complete(step);
        }
    }

    private void Tell(RaidPlan.RadioLine[] lines)
    {
        _radio = lines;
        _line = -1;
        _lineSeconds = RadioBreathSeconds;
    }

    /// <summary>Counts the step that is due as done, for checks and pictures.</summary>
    internal void Skip()
    {
        if (Current is RaidPlan.Step step)
        {
            Complete(step);
        }
    }

    /// <summary>Whoever is hit takes their hands off the keys and has to begin again.</summary>
    private bool Type(RaidPlan.Step step, bool begins, float deltaSeconds)
    {
        if (_work is null)
        {
            _work = begins ? 0f : null;
            _typing = LeansInSeconds;
            return false;
        }

        if (_session.Health.SecondsSinceHurt < deltaSeconds * 1.5f)
        {
            _work = null;
            return false;
        }

        _work += deltaSeconds;
        _typing -= deltaSeconds;
        if (_typing <= 0f && _work < step.Seconds + LeansInSeconds)
        {
            _typing = 0.11f + (_squad.Roll() * 0.12f);
            _squad.Sounds.Play("menu_move", 0.5f, 0.75f + (_squad.Roll() * 0.3f));
        }

        if (_work < step.Seconds + (2f * LeansInSeconds))
        {
            return false;
        }

        _work = null;
        _squad.Sounds.Play("menu_choose", 0.8f);
        if (step.CutsCameras)
        {
            _pieces?.SwitchCamerasOff();
        }

        _session.RefreshModels();
        return true;
    }

    /// <summary>The screen of the computer of this step: its middle, and the way it faces.</summary>
    internal (Vector3 Middle, Vector3 Faces)? Screen
    {
        get
        {
            if (_work is null || Current is not RaidPlan.Step step)
            {
                return null;
            }

            float[] post = _plan.Computers.MinBy(place => Vector2.Distance(new Vector2(place[0], place[1]), step.Place))!;
            float yaw = float.DegreesToRadians(post[2]);
            var faces = new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
            var at = new Vector2(post[0], post[1]);
            return (new Vector3(at.X, _squad.World.GroundHeight(at) + 1.055f, at.Y) - (faces * 0.14f), faces);
        }
    }

    /// <summary>Everybody who is left comes for the player.</summary>
    internal void BeginLastStand()
    {
        _held = _standSeconds = 0f;
        _attacks = 0;
        foreach (Guard guard in _squad.Guards)
        {
            if (guard.Body.IsAlive)
            {
                guard.Pursue(_squad.PlayerEye);
            }
        }
    }

    private void Complete(RaidPlan.Step step)
    {
        StepNumber++;
        Prompt = "";
        _hasBlown = false;
        switch (step.Goal)
        {
            case RaidGoal.Take:
                _squad.Sounds.Play("mag_out", 0.7f, 0.8f);
                _pieces?.Take(step.Place);
                break;
            case RaidGoal.Free:
                _squad.Sounds.Play("mag_out", 0.7f, 0.7f);
                _session.Soldiers.First(soldier => !soldier.IsHostile && !soldier.WatchesPlayer).Follows = true;
                break;
            case RaidGoal.Photograph:
                _squad.Sounds.Play("camera_off", 0.35f, 1.6f);
                break;
        }

        if (step.Radio is { Length: > 0 } lines)
        {
            Tell(lines);
        }

        if (step.Calls > 0)
        {
            SendAttackers(step.Calls);
        }

        if (Current is not RaidPlan.Step next)
        {
            return;
        }

        Banner = ("OBJECTIVE COMPLETE", next.Text, WaveMode.BannerSeconds);
        if (next.Goal == RaidGoal.Hold)
        {
            BeginLastStand();
        }

        _session.RefreshModels();
    }

    private bool IsClear(RaidPlan.Step step)
    {
        foreach (Guard guard in _squad.Guards)
        {
            if (guard.Body.IsAlive && Vector2.Distance(guard.Body.Position, step.Place) < step.RadiusMeters)
            {
                return false;
            }
        }

        return true;
    }

    private bool IsInView(RaidPlan.Step step)
    {
        FirstPersonCamera camera = _session.Combat!.CreateCamera(_session.Player, _squad.World, _session.HorizontalFocalScale);
        Vector3 to = new Vector3(step.Place.X, _squad.World.GroundHeight(step.Place) + 1.1f, step.Place.Y) - camera.WorldPosition;
        float distance = to.Length();
        Vector3 way = to / MathF.Max(distance, 0.001f);
        return distance < step.RadiusMeters && Vector3.Dot(way, camera.Forward3D) > LooksStraight
            && _squad.World.RayDistance(camera.WorldPosition, way, distance) > distance - SeenWithinMeters;
    }

    private bool Hold(RaidPlan.Step step, bool isThere, float deltaSeconds)
    {
        _standSeconds += deltaSeconds;
        _held += isThere ? deltaSeconds : 0f;
        if (_attacks < Attacks && _standSeconds >= FirstAttackSeconds + (_attacks * NextAttackSeconds))
        {
            _attacks++;
            SendAttackers(AttackersAtOnce);
        }

        _pieces?.SpinUp(_held / step.Seconds);
        return _held >= step.Seconds;
    }

    private void SendAttackers(int count)
    {
        // The reserves first, then those who lie where nobody looks.
        Vector3 eye = _squad.PlayerEye;
        Guard[] free = [.. _squad.Guards.Where(guard => !guard.Body.IsAlive)
            .OrderBy(guard => guard.Body.IsPresent && _squad.World.IsLineClear(eye, guard.Body.Feet + new Vector3(0f, 0.6f, 0f)))
            .ThenBy(guard => guard.Body.IsPresent).Take(count)];
        Vector2[] places = WaveMode.ChoosePlaces(_squad, _session.Player.Position, free.Length, isTaken: true, _reinforcements);
        for (int i = 0; i < places.Length; i++)
        {
            free[i].Hunt(_squad, places[i], _squad.Roll() * MathF.Tau);
        }

        _session.RefreshModels();
    }

    private bool Destroy(RaidPlan.Step step, bool isPlanted)
    {
        if (isPlanted && _fuse is null && !_hasBlown)
        {
            Vector2 to = Vector2.Normalize(step.Place - _session.Player.Position);
            Vector2 place = _session.Player.Position + (to * 0.6f);
            _charge = new Vector3(place.X, _squad.World.GroundHeight(place), place.Y);
            _fuse = step.Seconds;
            _beep = 0f;
            Note = step.Note;
            Prompt = "";
            _squad.Sounds.Play("mag_in", 0.6f, 0.9f);
            _pieces?.PlantCharge(_charge);
            _session.RefreshModels();
        }

        return _hasBlown;
    }

    private void UpdateCharge(float deltaSeconds)
    {
        if (_fuse is not float left)
        {
            return;
        }

        left -= deltaSeconds;
        _beep -= deltaSeconds;
        if (_beep <= 0f)
        {
            // Faster and faster.
            _beep = Math.Clamp(left * 0.14f, 0.08f, 0.7f);
            _squad.Sounds.PlayAt("beep", _charge, 0.6f, 7f);
        }

        _fuse = left > 0f ? left : null;
        if (left <= 0f)
        {
            Note = "";
            _hasBlown = true;
            Vector2 place = Current?.Place ?? new Vector2(_charge.X, _charge.Z);
            IsTruckWrecked |= _pieces?.Wreck(place) ?? true;
            _session.BlowUp(_charge, OutpostSession.TruckBlast);
            // The load goes up with it.
            _session.Combat!.Effects.Blast(new Vector3(place.X, _charge.Y + 1.6f, place.Y));
            _session.RefreshModels();
        }
    }

    private void UpdateRadio(float deltaSeconds)
    {
        if (_line >= _radio.Length)
        {
            return;
        }

        _lineSeconds -= deltaSeconds;
        if (_lineSeconds <= 0f && ++_line < _radio.Length)
        {
            _lineSeconds = _radio[_line].Seconds;
            _squad.Sounds.Speak(_radio[_line].Voice);
        }
    }
}
