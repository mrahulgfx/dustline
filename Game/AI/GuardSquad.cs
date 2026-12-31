using System.Numerics;
using Dustline.Engine.Navigation;
using Dustline.Engine.Physics;
using Dustline.Game.Audio;
using Dustline.Game.Characters.Player;
using Dustline.Game.Characters.Soldiers;
using Dustline.Game.Combat;
using Dustline.Game.Configuration;

namespace Dustline.Game.AI;

/// <summary>
/// All guards of a level: what they share, what they hear and tell each other, whose turn it is to run or fire, and
/// what their bullets do.
/// </summary>
/// <remarks>Ported from <c>GameInRust/native/src/soldier.rs</c>, numbers included.</remarks>
public sealed class GuardSquad
{
    // Before the difficulty.
    private const float ShotDamage = 5.5f;
    private const float ShotRangeMeters = 90f;
    private const int MostFiring = 3;
    private const float CallMeters = 10f;
    private const float FarCallMeters = 20f;
    // Of the distance a noise carries, the part within which it means a fight and not just a look.
    private const float AlarmingPart = 0.4f;
    private const float NearMissMeters = 1.3f;
    private const float RushMeters = 5f;
    private const float SearchFallenMeters = 1.2f;
    private const float PlayerRoomMeters = 0.8f;

    private readonly IReadOnlyList<Soldier> _soldiers;
    private readonly ShotTargets _targets;
    private readonly CombatEffects _effects;
    private readonly PlayerHealth _playerHealth;
    private readonly Random _dice = new(5);
    private readonly List<Vector2> _rushRoute = new(256);
    private readonly List<Guard> _calls = new(16);
    private int _fighting;
    private float _soundTime;
    internal SoundCues Sounds { get; }

    /// <param name="soldiers">Everybody in the level. The hostile ones become guards.</param>
    /// <param name="world">What stops people, sight and routes.</param>
    /// <param name="targets">What bullets meet.</param>
    /// <param name="effects">Shows their shots.</param>
    /// <param name="playerHealth">Takes the damage.</param>
    /// <param name="sounds">Receives positional sounds for the next draw.</param>
    public GuardSquad(IReadOnlyList<Soldier> soldiers, CollisionWorld world, ShotTargets targets, CombatEffects effects,
        PlayerHealth playerHealth, SoundCues? sounds = null)
    {
        _soldiers = soldiers;
        World = world;
        Grid = new NavigationGrid(world);
        _targets = targets;
        _effects = effects;
        Sounds = sounds ?? new SoundCues();
        _playerHealth = playerHealth;
        Guards = [.. soldiers.Where(soldier => soldier.IsHostile).Select((soldier, number) => new Guard(soldier, number))];
    }

    public Guard[] Guards { get; }

    /// <summary>How well they see and shoot and how hard they hit.</summary>
    public Difficulty Difficulty { get; set; } = Difficulty.Normal;

    internal float Sharpness => Difficulty.Sharpness;

    public CollisionWorld World { get; }

    public NavigationGrid Grid { get; }

    /// <summary>The player's eyes in world meters.</summary>
    public Vector3 PlayerEye { get; private set; }

    /// <summary>Where the player stands (X, Z).</summary>
    public Vector2 PlayerPlace => new(PlayerEye.X, PlayerEye.Z);

    public bool IsPlayerDown => !_playerHealth.IsAlive;

    /// <summary>Whether anybody who is left fights the player.</summary>
    public bool IsFighting
    {
        get
        {
            foreach (Guard guard in Guards)
            {
                if (guard.Alert == GuardAlert.Fight && guard.Body.IsAlive)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Shots fired at the player so far, for checks.</summary>
    public int ShotsFired { get; private set; }

    /// <summary>Half of them at most run at any time, while the others keep the player's head down.</summary>
    internal bool MayRun
    {
        get
        {
            int running = 0;
            foreach (Guard guard in Guards)
            {
                running += guard.Body.IsAlive && guard.Fight.IsRunning ? 1 : 0;
            }

            return running < Math.Max(1, _fighting / 2);
        }
    }

    /// <summary>Only a few fire at the same moment. The others move and wait for their turn.</summary>
    internal bool MayFire
    {
        get
        {
            int firing = 0;
            foreach (Guard guard in Guards)
            {
                firing += guard.Body.IsAlive && guard.Fight.IsFiring ? 1 : 0;
            }

            return firing < MostFiring;
        }
    }

    /// <summary>Advances everybody by one step.</summary>
    public void Update(PlayerController player, float deltaSeconds)
    {
        PlayerEye = new Vector3(player.Position.X, World.GroundHeight(player.Position) + player.EyeHeightMeters, player.Position.Y);
        _fighting = 0;
        foreach (Guard guard in Guards)
        {
            _fighting += guard.Body.IsAlive && guard.Alert == GuardAlert.Fight ? 1 : 0;
        }

        _soundTime += deltaSeconds;
        AnswerCalls();
        for (int i = 0; i < _soldiers.Count; i++)
        {
            if (!_soldiers[i].IsHostile && _soldiers[i].IsPresent)
            {
                _soldiers[i].Update(deltaSeconds, World, player.Position);
            }
        }

        foreach (Guard guard in Guards)
        {
            if (!guard.Body.IsPresent)
            {
                continue;
            }

            guard.Update(this, deltaSeconds);
            guard.Audio.Update(guard, this, _soundTime, deltaSeconds);
        }

        MakeRoom(deltaSeconds);
        PushPlayer(player);
    }

    /// <summary>The player has fired: those it passes duck, and those who hear it come.</summary>
    /// <param name="origin">The player's eyes.</param>
    /// <param name="direction">The way of the bullet.</param>
    /// <param name="distance">How far it went.</param>
    /// <param name="noiseMeters">How far the shot is heard.</param>
    public void OnPlayerShot(Vector3 origin, Vector3 direction, float distance, float noiseMeters)
    {
        foreach (Guard guard in Guards)
        {
            if (!guard.Body.IsAlive)
            {
                continue;
            }

            float away = Vector3.Distance(origin, guard.Body.Feet);
            if (guard.Alert == GuardAlert.Calm && away < noiseMeters * AlarmingPart)
            {
                guard.BeginFight(origin);
                Shout(guard);
            }
            else if (guard.Alert != GuardAlert.Fight && away < noiseMeters)
            {
                guard.Investigate(origin, 0.5f);
            }

            Vector3 chest = guard.Body.Feet + new Vector3(0f, 1.2f, 0f) - origin;
            float along = Vector3.Dot(chest, direction);
            if (guard.Alert == GuardAlert.Fight && along > 0f && along < distance + 2f
                && (chest - (direction * along)).Length() < NearMissMeters)
            {
                guard.Fight.OnNearMiss(this);
            }
        }
    }

    /// <summary>A loud noise that nobody fired at them: whoever hears it goes to look.</summary>
    internal void Hear(Vector3 at, float meters)
    {
        foreach (Guard guard in Guards)
        {
            if (guard.Body.IsAlive && guard.Alert != GuardAlert.Fight && Vector3.Distance(at, guard.Body.Feet) < meters)
            {
                guard.Investigate(at, 0.5f);
            }
        }
    }

    /// <summary>Whether the player stands over a fallen guard whose rounds nobody has taken yet, and takes them.</summary>
    public bool TryTakeRounds()
    {
        foreach (Guard guard in Guards)
        {
            if (guard.Body.IsPresent && !guard.Body.IsAlive && !guard.IsSearched && Vector2.Distance(guard.Body.Position, PlayerPlace) < SearchFallenMeters)
            {
                return guard.IsSearched = true;
            }
        }

        return false;
    }

    public void Reset()
    {
        _calls.Clear();
        ShotsFired = 0;
        _soundTime = 0f;
        for (int i = 0; i < _soldiers.Count; i++)
        {
            _soldiers[i].Reset();
        }

        foreach (Guard guard in Guards)
        {
            guard.Reset();
        }
    }

    /// <summary>Everybody leaves the level, for those who are sent in later.</summary>
    internal void Dismiss()
    {
        for (int i = 0; i < _soldiers.Count; i++)
        {
            _soldiers[i].Leave();
        }
    }

    internal float Roll() => _dice.NextSingle();

    /// <summary>Calls the others. They hear it on the next step.</summary>
    internal void Shout(Guard guard) => _calls.Add(guard);

    internal bool IsTaken(Vector2 place)
    {
        foreach (Guard guard in Guards)
        {
            if (guard.Body.IsAlive && guard.Fight.Taken is Vector2 taken && Vector2.Distance(taken, place) < 1.4f)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Without cover to run to: about five meters along the way to the player.</summary>
    internal Vector2 FindRush(Vector2 from)
    {
        Grid.FindRoute(from, PlayerPlace, _rushRoute);
        float left = RushMeters;
        foreach (Vector2 corner in _rushRoute)
        {
            float way = Vector2.Distance(from, corner);
            from = Vector2.Lerp(from, corner, MathF.Min(1f, left / MathF.Max(0.01f, way)));
            left -= way;
            if (left <= 0f)
            {
                break;
            }
        }

        return Grid.FindFree(from);
    }

    /// <summary>Nobody fires through a comrade, or at a wall right in front of them.</summary>
    internal bool HasClearShot(Guard shooter, Vector3 muzzle, Vector3 spot, bool isVisible)
    {
        float distance = Vector3.Distance(muzzle, spot);
        Vector3 way = (spot - muzzle) / distance;
        for (int i = 0; i < _soldiers.Count; i++)
        {
            Soldier other = _soldiers[i];
            Vector3 to = other.Feet + new Vector3(0f, 1.2f, 0f) - muzzle;
            float along = Vector3.Dot(to, way);
            Vector3 off = to - (way * along);
            if (other != shooter.Body && other.IsAlive && along > 0f && along < distance && new Vector2(off.X, off.Z).Length() < 0.5f)
            {
                return false;
            }
        }

        return World.RayDistance(muzzle, way, distance) >= distance * (isVisible ? 0.999f : 0.55f);
    }

    /// <summary>One shot. A hit still has to get past everything that is drawn, which has gaps and edges the boxes lack.</summary>
    /// <param name="muzzle">Where it leaves the barrel.</param>
    /// <param name="spot">Where it is meant to go.</param>
    /// <param name="hits">Whether the shooter does it right.</param>
    internal void Fire(Vector3 muzzle, Vector3 spot, bool hits)
    {
        ShotsFired++;
        Vector3 to = spot - muzzle;
        Vector3 across = Vector3.Normalize(Vector3.Cross(to, Vector3.UnitY));
        // Into the chest, or past a shoulder close enough to be noticed.
        Vector3 aim = hits
            ? to - new Vector3(0f, 0.3f, 0f)
            : to + (across * (Roll() < 0.5f ? 1f : -1f) * (0.4f + (Roll() * 0.6f))) + new Vector3(0f, (Roll() * 0.8f) - 0.5f, 0f);
        float distance = aim.Length();
        Vector3 way = aim / distance;
        ShotTargets.Hit? wall = _targets.TraceScenery(muzzle, way, ShotRangeMeters);
        bool lands = hits && !(wall?.Distance < distance - 0.3f);
        float listenerDistance = Vector3.Distance(PlayerEye, muzzle);
        Sounds.GuardShot(muzzle, listenerDistance);
        if (!lands && listenerDistance > 3f && !(wall?.Distance < distance - 0.3f))
        {
            Sounds.PlayAt("whiz", PlayerEye + (Vector3.Normalize(muzzle - PlayerEye) * 0.7f), 0.6f, 3f);
        }

        _effects.MuzzleFlash(muzzle, way);
        _effects.Tracer(muzzle, lands ? muzzle + (way * (distance - 0.4f)) : wall?.Point ?? muzzle + (way * ShotRangeMeters));
        if (lands)
        {
            Sounds.Play("thud", 0.8f);
            _playerHealth.Hurt(ShotDamage * Difficulty.Damage, muzzle);
        }
        else if (wall is ShotTargets.Hit hit)
        {
            Sounds.Impact(hit);
            _effects.Impact(hit.Point, hit.Normal, hit.Surface);
        }
    }

    private void AnswerCalls()
    {
        foreach (Guard caller in _calls)
        {
            foreach (Guard guard in Guards)
            {
                float distance = Vector2.Distance(caller.Body.Position, guard.Body.Position);
                if (guard == caller || !guard.Body.IsAlive || guard.Alert == GuardAlert.Fight || distance >= FarCallMeters)
                {
                    continue;
                }

                // A call for a fight brings the close ones into it. Every other call brings them over to look.
                if (caller.Alert == GuardAlert.Fight && distance < CallMeters)
                {
                    guard.BeginFight(caller.Goal);
                }
                else
                {
                    guard.Investigate(caller.Goal, 0.6f);
                }
            }
        }

        _calls.Clear();
    }

    /// <summary>Keeps soldiers from standing inside each other and from walking in a clump: they make room step by step.</summary>
    private void MakeRoom(float deltaSeconds)
    {
        for (int i = 0; i < _soldiers.Count; i++)
        {
            for (int j = i + 1; j < _soldiers.Count; j++)
            {
                (Soldier a, Soldier b) = (_soldiers[i], _soldiers[j]);
                Vector2 gap = a.Position - b.Position;
                float distance = gap.Length();
                if (distance >= 1.7f || !a.IsAlive || !b.IsAlive)
                {
                    continue;
                }

                // On the move they keep further apart than side by side behind a wall.
                float room = MathF.Min(a.Velocity.Length(), b.Velocity.Length()) > 0.5f ? 1.7f : 0.9f;
                float push = MathF.Min(MathF.Max(0f, room - distance) * (1f - MathF.Exp(-10f * deltaSeconds)) / 2f, 1.2f * deltaSeconds);
                Vector2 way = distance < 0.001f ? Vector2.UnitX : gap / distance;
                Yield(a, way * push, deltaSeconds);
                Yield(b, way * -push, deltaSeconds);
            }
        }
    }

    private void Yield(Soldier soldier, Vector2 push, float deltaSeconds)
    {
        if (push == Vector2.Zero)
        {
            return;
        }

        // Nobody is hurried along by the one behind, and whoever has someone in the way steps round them.
        float speed = soldier.Velocity.Length();
        if (speed > 0.001f)
        {
            Vector2 on = soldier.Velocity / speed;
            float against = Vector2.Dot(push, on);
            push -= on * against;
            if (against < 0f)
            {
                var side = new Vector2(-on.Y, on.X);
                side = Vector2.Dot(push, side) < 0f ? -side : side;
                push += (on * MathF.Max(against, -0.35f * speed * deltaSeconds)) - (side * against);
            }
        }

        soldier.Shift(push, World);
    }

    /// <summary>Bodies are solid: walking into one pushes the player back.</summary>
    private void PushPlayer(PlayerController player)
    {
        for (int i = 0; i < _soldiers.Count; i++)
        {
            Vector2 away = player.Position - _soldiers[i].Position;
            float distance = away.Length();
            if (_soldiers[i].IsAlive && distance < PlayerRoomMeters)
            {
                player.Push((distance > 0.001f ? away / distance : Vector2.UnitX) * (PlayerRoomMeters - distance), World);
            }
        }
    }
}
