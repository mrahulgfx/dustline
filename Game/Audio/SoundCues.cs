using System.Numerics;
using Dustline.Engine.Scene;
using Dustline.Game.Combat;

namespace Dustline.Game.Audio;

/// <summary>One simulation's sounds, retained across fixed steps until the next draw.</summary>
public sealed class SoundCues
{
    internal readonly record struct Cue(string Name, float Volume, float Speed, Vector3 At, float Reach, bool Radio, float Echo = 0f, bool IsNear = false);

    internal const float Effects = 0.7f;
    private readonly Dictionary<string, float> _last = new(10);
    private float _quietUntil;
    private readonly Random _random = new();
    internal List<Cue> Pending { get; } = new(256);
    internal int Generation { get; private set; }

    public void Play(string name, float volume = 1f, float speed = 1f) =>
        Add(new(name, volume, speed, default, 0f, false));

    public void PlayAt(string name, Vector3 at, float volume, float reach) =>
        Add(new(name, volume, 0.95f + _random.NextSingle() * 0.1f, at, reach, false));

    /// <summary>Somebody speaks, over the radio or in the same room. Lines wait for one another.</summary>
    public void Speak(string name, bool isOverRadio = true) => Add(new(name, 1.05f, 1f, default, 0f, true, IsNear: !isOverRadio));

    private void Add(Cue cue)
    {
        // A headless or minimized session can step indefinitely without a draw.
        if (Pending.Count < Pending.Capacity)
        {
            Pending.Add(cue);
        }
    }

    internal IReadOnlyList<LevelEnvironment.Room> Rooms { get; set; } = [];

    internal bool Indoors(Vector3 at)
    {
        for (int i = 0; i < Rooms.Count; i++)
        {
            var room = Rooms[i];
            if (!room.IsOutdoors && at.X > room.Min[0] && at.X < room.Max[0] && at.Y > room.Min[1] && at.Y < room.Max[1]
                && at.Z > room.Min[2] && at.Z < room.Max[2])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What steps in the open sound like here.</summary>
    internal string[] StepOutside { get; set; } = Takes.StepSand;

    internal bool HasIndoorRifle { get; set; }
    internal bool HasGoshawkReports { get; set; }

    internal void PlayerShot(Vector3 eye, string[] takes, bool isQuiet, float volume)
    {
        // Only the rifle has a report of its own for rooms, with the room in it. Outside, the hills answer.
        bool isRoom = Indoors(eye);
        string report = HasIndoorRifle && isRoom && takes[0] == Takes.Rifle[0] ? "flow_indoor" : Take(takes);
        float speed = (isQuiet ? 1f : 0.90f) + (Roll() * 0.08f);
        Add(new(report, volume, speed, default, 0f, false, isRoom || isQuiet ? 0f : 1f));
    }

    internal void GuardShot(Vector3 muzzle, float distance)
    {
        // Keep the recorded perspective change independent of the half-volume distance.
        const float reach = 26f;
        bool distant = distance > 15f;
        bool isRoom = Indoors(muzzle);
        string report = !HasGoshawkReports ? Take(Takes.GoshawkFar)
            : distant ? "goshawk_distant"
            : isRoom ? "goshawk_indoor" : "goshawk_close";
        float volume = !HasGoshawkReports ? 0.33f : distant ? 0.45f : 0.39f;
        Add(new(report, volume, 1f + (Roll() * 0.04f), muzzle, reach, false, isRoom ? 0f : 1f));
    }

    internal float Roll() => _random.NextSingle();

    internal string Take(string[] takes) => takes[_random.Next(takes.Length)];

    internal void Say(string name, Vector3 at, int number, float now)
    {
        float pause = name switch
        {
            "say_hurt0" => 3.5f,
            "say_death0" => 1.2f,
            "say_body0" => 10f,
            "say_what0" => 14f,
            _ => 24f
        };
        if ((_last.TryGetValue(name, out float last) && now - last < pause) || (pause >= 14f && now < _quietUntil))
        {
            return;
        }

        _last[name] = now;
        if (name is not ("say_hurt0" or "say_death0"))
        {
            _quietUntil = now + 5f;
        }

        float voice = 0.9f + (0.17f * ((number * 0.618f) % 1f));
        Add(new(name, 0.55f / Effects, voice, at, 12f, false));
    }

    internal void Impact(ShotTargets.Hit hit)
    {
        if (hit.Soldier is not null)
        {
            PlayAt(Take(hit.IsHead ? Takes.Head : Takes.Body), hit.Point, 0.95f, 22f);
            return;
        }

        string[] takes = hit.Surface switch
        {
            SurfaceKind.Metal => Takes.Metal,
            SurfaceKind.Glass => Takes.Glass,
            SurfaceKind.Earth => Takes.Earth,
            _ => Takes.Stone
        };
        PlayAt(Take(takes), hit.Point, 0.7f, 10f);
        if (hit.Surface is SurfaceKind.Metal or SurfaceKind.Stone && Roll() < 0.08f)
        {
            PlayAt(Take(Takes.Ricochet), hit.Point, 0.45f, 10f);
        }
    }

    internal void Reset()
    {
        Pending.Clear();
        _last.Clear();
        _quietUntil = 0f;
        Generation++;
    }
}
