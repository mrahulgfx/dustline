using System.Numerics;

namespace Dustline.Game.Audio;

/// <summary>One simulation's sounds, retained across fixed steps until the next draw.</summary>
public sealed class SoundCues
{
    internal readonly record struct Cue(string Name, float Volume, float Speed, Vector3 At, float Reach, bool Radio);

    private readonly Random _random = new();
    internal List<Cue> Pending { get; } = new(256);
    internal int Generation { get; private set; }

    public void Play(string name, float volume = 1f, float speed = 1f) =>
        Pending.Add(new(name, volume, speed, default, 0f, false));

    public void PlayAt(string name, Vector3 at, float volume, float reach) =>
        Pending.Add(new(name, volume, 0.95f + _random.NextSingle() * 0.1f, at, reach, false));

    public void Speak(string name) => Pending.Add(new(name, 1.05f, 1f, default, 0f, true));

    internal void Reset()
    {
        Pending.Clear();
        Generation++;
    }
}
