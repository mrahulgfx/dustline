using System.Numerics;

namespace Dustline.Engine.Audio;

/// <summary>Fixed effect pool with independent looping ambience and sequential speech.</summary>
public sealed class AudioMixer(IAudioOutput output, float master, float effects, float voice)
{
    /// <summary>Number of device slots required, including speech and ambience.</summary>
    public const int Slots = 64;
    private const int Speech = Slots - 1;
    private const int Ambience = Speech - 1;
    private readonly Vector2[] _gains = new Vector2[Ambience];
    private const int LineLimit = 256;
    private readonly Queue<(string Name, float Volume)> _lines = new(LineLimit);
    private int _next;

    /// <summary>Current effects and ambience multiplier.</summary>
    public float Duck { get; private set; } = 1f;

    /// <summary>Linear gain at a distance in meters, half volume at reach.</summary>
    public static float Heard(float distance, float reach) => reach / (reach + distance);

    /// <summary>Queue a non-overlapping voice line. Keep existing lines if the backlog is full.</summary>
    public void Speak(string name, float volume)
    {
        if (_lines.Count < LineLimit)
        {
            _lines.Enqueue((name, volume));
        }
    }

    /// <summary>Play an effect. Offset is in meters, right is the listener's unit right vector.</summary>
    public void Play(string name, float volume, float speed, Vector3 offset, Vector3 right, float reach)
    {
        float pan = 0f;
        if (reach > 0f)
        {
            float distance = offset.Length();
            volume *= Heard(distance, reach);
            pan = Vector3.Dot(offset, right) / MathF.Max(0.8f, distance);
        }

        int slot = _next;
        for (int i = 0; i < Ambience && output.Playing(slot); i++)
        {
            slot = (slot + 1) % Ambience;
        }

        if (output.Playing(slot))
        {
            output.Stop(slot);
        }

        _next = (slot + 1) % Ambience;
        Vector2 gain = new Vector2(MathF.Min(1f, 1f - pan), MathF.Min(1f, 1f + pan)) * (master * effects * volume);
        _gains[slot] = gain;
        output.Start(slot, name, speed, gain.X * Duck, gain.Y * Duck, false);
    }

    /// <summary>Advance speech and ducking once per draw. Returns true on a new line.</summary>
    public bool Update(float seconds, string ambience, float volume)
    {
        bool started = false;
        if (!output.Playing(Speech) && _lines.TryDequeue(out var line))
        {
            float level = master * voice * line.Volume;
            output.Start(Speech, line.Name, 1f, level, level, false);
            started = true;
        }

        float dt = Math.Clamp(seconds, 0f, 0.1f);
        float previous = Duck;
        Duck = output.Playing(Speech) ? MathF.Max(0.3f, Duck - (dt * 3.5f)) : MathF.Min(1f, Duck + dt);
        if (Duck != previous)
        {
            for (int i = 0; i < Ambience; i++)
            {
                if (output.Playing(i))
                {
                    output.SetGain(i, _gains[i].X * Duck, _gains[i].Y * Duck);
                }
            }
        }

        float air = volume * Duck * master * effects;
        if (output.Playing(Ambience))
        {
            output.SetGain(Ambience, air, air);
        }
        else
        {
            output.Start(Ambience, ambience, 1f, air, air, true);
        }

        return started;
    }

    /// <summary>Cancel queued speech and all playing clips.</summary>
    public void Reset()
    {
        _lines.Clear();
        Duck = 1f;
        for (int i = 0; i < Slots; i++)
        {
            output.Stop(i);
        }
    }
}
