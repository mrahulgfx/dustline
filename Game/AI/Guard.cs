using System.Numerics;
using Dustline.Game.Characters.Soldiers;

namespace Dustline.Game.AI;

/// <summary>What a guard believes is going on.</summary>
public enum GuardAlert
{
    /// <summary>An ordinary day.</summary>
    Calm,

    /// <summary>On the way to look at something seen or heard.</summary>
    Search,

    Fight
}

/// <summary>What one hostile soldier sees, hears and makes of it. Fighting itself is <see cref="GuardFight"/>.</summary>
/// <remarks>Ported from <c>watch</c> and <c>think</c> in <c>GameInRust/native/src/soldier.rs</c>, numbers included.</remarks>
public sealed class Guard
{
    private const float NoticeMeters = 18f;
    // Closer than this they notice somebody behind them as well.
    private const float TouchMeters = 3.5f;
    // Half of what they see to either side: 45 degrees.
    private const float ViewCosine = 0.707f;
    private const float SearchMetersPerSecond = 2.4f;
    private const float ScanSeconds = 4f;
    private const float InvestigateFrom = 0.4f;
    private const float GlanceFrom = 0.12f;
    private const float BodySightMeters = 15f;

    private readonly GuardFight _fight;
    private float _health;
    private float? _scanSeconds;
    private float _scanYaw;
    private int _sweepsLeft = 1;

    /// <param name="body">The soldier it decides for.</param>
    /// <param name="number">Sets this one apart from the others.</param>
    public Guard(Soldier body, int number)
    {
        Body = body;
        Number = number;
        _fight = new GuardFight(this);
        Reset();
    }

    internal GuardSounds Audio { get; } = new();

    public Soldier Body { get; }

    public int Number { get; }

    public GuardAlert Alert { get; private set; }

    /// <summary>How sure they are that they see the player, from 0 to 1.</summary>
    public float Awareness { get; private set; }

    /// <summary>Where they last saw or heard something, in world meters.</summary>
    public Vector3 Goal { get; internal set; }

    /// <summary>What they do in a fight.</summary>
    public GuardFight Fight => _fight;

    /// <summary>Sent against the player: they always come, and never lose them for good.</summary>
    public bool Hunts { get; private set; }

    /// <summary>Somebody has found them dead, and need not find them again.</summary>
    internal bool IsFound { get; set; }

    /// <summary>The player has taken the rounds of the fallen.</summary>
    internal bool IsSearched { get; set; }

    public void Reset()
    {
        _dazed = 0f;
        Body.Reset();
        Audio.Reset();
        _health = Body.Health;
        Alert = GuardAlert.Calm;
        Awareness = 0f;
        Goal = default;
        IsFound = IsSearched = Hunts = false;
        _scanSeconds = null;
        _sweepsLeft = 1;
        _fight.Reset();
    }

    /// <summary>Enters the level at a place and goes for the player.</summary>
    internal void Hunt(GuardSquad squad, Vector2 place, float yawRadians)
    {
        Reset();
        Body.Arrive(place, yawRadians, squad.World);
        Hunts = true;
        BeginFight(squad.PlayerEye);
    }

    /// <summary>Leaves the post for good and goes for the player.</summary>
    internal void Pursue(Vector3 player)
    {
        Hunts = true;
        BeginFight(player);
    }

    /// <summary>Goes to look at a place.</summary>
    /// <param name="place">Where, in world meters.</param>
    /// <param name="awareness">How sure they are by now, at least.</param>
    /// <param name="sweeps">How many places near it they look at as well.</param>
    internal void Investigate(Vector3 place, float awareness, int sweeps = 1)
    {
        Alert = GuardAlert.Search;
        Goal = place;
        Awareness = MathF.Max(Awareness, awareness);
        _scanSeconds = null;
        _sweepsLeft = Math.Max(_sweepsLeft, sweeps);
    }

    internal void BeginFight(Vector3 player)
    {
        if (Alert != GuardAlert.Fight)
        {
            Alert = GuardAlert.Fight;
            Awareness = 1f;
            Goal = player;
            _fight.Begin();
        }
    }

    private float _dazed;

    /// <summary>Whether a flashbang has blinded them.</summary>
    public bool IsDazed => _dazed > 0f;

    internal void Daze(float seconds) => _dazed = MathF.Max(_dazed, seconds);

    /// <summary>The player got away: they comb the place where they last saw them.</summary>
    internal void LoseSight()
    {
        Awareness = 0.6f;
        Investigate(Goal, 0.6f, sweeps: 3);
    }

    internal void Update(GuardSquad squad, float deltaSeconds)
    {
        if (!Body.IsAlive)
        {
            Body.Update(deltaSeconds, squad.World, squad.PlayerPlace);
            return;
        }

        if (Body.Health < _health)
        {
            _health = Body.Health;
            BeginFight(squad.PlayerEye);
            Goal = squad.PlayerEye;
            _fight.OnHurt(squad);
        }

        if (Body.IsStaggering)
        {
            Body.Stagger(deltaSeconds, squad.World);
            return;
        }

        if (IsDazed)
        {
            // Blind and deaf: they stand where they are, bent away from the light.
            _dazed -= deltaSeconds;
            Body.Halt(deltaSeconds, squad.World);
            Body.Act(new SoldierMotion { Crouch = true }, deltaSeconds, squad.World);
            return;
        }

        if (squad.IsPlayerDown)
        {
            // It is over. They stand where they are and lower their rifles.
            Body.Halt(deltaSeconds, squad.World);
            Body.Act(default, deltaSeconds, squad.World);
            return;
        }

        if (Alert == GuardAlert.Fight)
        {
            _fight.Update(squad, deltaSeconds);
            return;
        }

        Watch(squad, deltaSeconds);
        if (Alert == GuardAlert.Search)
        {
            Search(squad, deltaSeconds);
        }
        else if (Alert == GuardAlert.Calm)
        {
            LookForFallen(squad);
            // The head turns first; only then do they walk over.
            Body.Update(deltaSeconds, squad.World, squad.PlayerPlace, squad.Grid, Awareness > GlanceFrom ? squad.PlayerEye : null);
        }
        else
        {
            Body.Act(default, deltaSeconds, squad.World);
        }
    }

    private void Watch(GuardSquad squad, float deltaSeconds)
    {
        Vector3 to = squad.PlayerEye - Body.Eye;
        float distance = to.Length();
        var flat = new Vector2(to.X, to.Z);
        bool isAhead = Vector2.Dot(Body.Facing, flat) > ViewCosine * flat.Length();
        if (distance > NoticeMeters || !(isAhead || distance < TouchMeters) || !squad.World.IsLineClear(Body.Eye, squad.PlayerEye))
        {
            Awareness = MathF.Max(0f, Awareness - (deltaSeconds * 0.2f));
            return;
        }

        float clear = 1f - (0.8f * distance / NoticeMeters);
        float sharpness = squad.Sharpness * (Alert == GuardAlert.Search ? 1.6f : 1f);
        Awareness += deltaSeconds * (0.25f + (1.1f * clear)) * sharpness;
        if (Awareness >= 1f)
        {
            BeginFight(squad.PlayerEye);
            squad.Shout(this);
        }
        else if (Awareness > InvestigateFrom)
        {
            Investigate(squad.PlayerEye, Awareness);
        }
    }

    private void Search(GuardSquad squad, float deltaSeconds)
    {
        var goal = new Vector2(Goal.X, Goal.Z);
        Vector2? way = _scanSeconds is null && Vector2.Distance(Body.Position, goal) > 1f
            ? Body.Walk(squad.Grid.FindFree(goal), SearchMetersPerSecond, deltaSeconds, squad.World, squad.Grid)
            : null;
        if (way is Vector2 ahead)
        {
            Body.TurnTowards(MathF.Atan2(ahead.X, ahead.Y), deltaSeconds);
            Body.Act(default, deltaSeconds, squad.World);
            return;
        }

        // Rifle up, they sweep left and right once each before giving up.
        Body.Halt(deltaSeconds, squad.World);
        if (_scanSeconds is null)
        {
            _scanYaw = Body.YawRadians;
        }

        float seconds = _scanSeconds ?? 0f;
        float off = Body.TurnTowards(_scanYaw + (MathF.PI / 4f * MathF.Sin(seconds * 1.6f)), deltaSeconds);
        seconds += off < 0.2f ? deltaSeconds : 0f;
        _scanSeconds = seconds;
        if (seconds > ScanSeconds)
        {
            _scanSeconds = null;
            if (_sweepsLeft > 0)
            {
                // Not here: somewhere close by. Each takes another direction, so that together they comb the area.
                _sweepsLeft--;
                float roll = squad.Roll();
                (float sin, float cos) = MathF.SinCos((Number * 2.4f) + (_sweepsLeft * 1.3f) + roll);
                Vector2 next = squad.Grid.FindFree(goal + (new Vector2(sin, cos) * (6f + (roll * 7f))));
                Goal = new Vector3(next.X, squad.World.GroundHeight(next) + 1.5f, next.Y);
            }
            else
            {
                _sweepsLeft = 1;
                Alert = GuardAlert.Calm;
                Awareness = MathF.Min(Awareness, 0.3f);
            }
        }

        Body.Act(new SoldierMotion { AimPitchRadians = 0.05f }, deltaSeconds, squad.World);
    }

    /// <summary>A comrade on the ground: they call out, and everyone near starts looking.</summary>
    private void LookForFallen(GuardSquad squad)
    {
        foreach (Guard other in squad.Guards)
        {
            Vector2 to = other.Body.Position - Body.Position;
            float distance = to.Length();
            if (other.Body.IsPresent && !other.Body.IsAlive && !other.IsFound && distance < BodySightMeters && Vector2.Dot(Body.Facing, to) > 0.6f * distance
                && squad.World.IsLineClear(Body.Eye, other.Body.Feet + new Vector3(0f, 0.6f, 0f)))
            {
                Audio.Queue("say_body0", 0.4f);
                other.IsFound = true;
                squad.Shout(this);
                Investigate(other.Body.Feet, 0.7f, sweeps: 3);
                return;
            }
        }
    }
}
