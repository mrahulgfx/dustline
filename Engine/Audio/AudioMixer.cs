using System.Numerics;

namespace Dustline.Engine.Audio;

/// <summary>Fixed effect pool with independent looping ambience and sequential speech.</summary>
public sealed class AudioMixer(IAudioOutput output, float master, float effects, float voice)
{
    /// <summary>Number of device slots required, including speech and ambience.</summary>
    public const int Slots = 65;
    private const int Speech = Slots - 1;
    private const int Ambience = Speech - 1;
    private const int Music = Ambience - 1;
    private const int Menu = Music - 1;
    private readonly Vector2[] _gains = new Vector2[Menu];
    private const int LineLimit = 256;
    private readonly Queue<(string Name, float Volume, bool IsOverRadio)> _lines = new(LineLimit);
    private int _next;
    private float _music;
    private string _tune = "";

    /// <summary>Linear gain of everything, heard by whatever starts from now on.</summary>
    public float Master { get; set; } = master;

    /// <summary>Current effects and ambience multiplier.</summary>
    public float Duck { get; private set; } = 1f;

    /// <summary>Linear gain at a distance in meters, half volume at reach.</summary>
    public static float Heard(float distance, float reach) => reach / (reach + distance);

    /// <summary>Queue a non-overlapping voice line. Keep existing lines if the backlog is full.</summary>
    public void Speak(string name, float volume, bool isOverRadio = true)
    {
        if (_lines.Count < LineLimit)
        {
            _lines.Enqueue((name, volume, isOverRadio));
        }
    }

    /// <summary>Play an effect. Offset is in meters, right is the listener's unit right vector. Echo is how much of it comes back, from 0 to 1.</summary>
    public void Play(string name, float volume, float speed, Vector3 offset, Vector3 right, float reach, float echo = 0f)
    {
        float pan = 0f;
        if (reach > 0f)
        {
            float distance = offset.Length();
            volume *= Heard(distance, reach);
            pan = Vector3.Dot(offset, right) / MathF.Max(0.8f, distance);
        }

        int slot = _next;
        for (int i = 0; i < Menu && output.Playing(slot); i++)
        {
            slot = (slot + 1) % Menu;
        }

        if (output.Playing(slot))
        {
            output.Stop(slot);
        }

        _next = (slot + 1) % Menu;
        Vector2 gain = new Vector2(MathF.Min(1f, 1f - pan), MathF.Min(1f, 1f + pan)) * (Master * effects * volume);
        _gains[slot] = gain;
        output.Start(slot, name, speed, gain.X * Duck, gain.Y * Duck, false, echo);
    }

    /// <summary>Advance speech and ducking once per draw. Returns true on a new line over the radio.</summary>
    public bool Update(float seconds, string ambience, float volume)
    {
        bool started = false;
        if (!output.Playing(Speech) && _lines.TryDequeue(out var line))
        {
            float level = Master * voice * line.Volume;
            output.Start(Speech, line.Name, 1f, level, level, false);
            started = line.IsOverRadio;
        }

        float dt = Math.Clamp(seconds, 0f, 0.1f);
        float previous = Duck;
        Duck = output.Playing(Speech) ? MathF.Max(0.3f, Duck - (dt * 3.5f)) : MathF.Min(1f, Duck + dt);
        if (Duck != previous)
        {
            for (int i = 0; i < Menu; i++)
            {
                if (output.Playing(i))
                {
                    output.SetGain(i, _gains[i].X * Duck, _gains[i].Y * Duck);
                }
            }
        }

        float air = volume * Duck * Master * effects;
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

    /// <summary>A click of a menu, which is heard while everything else is held. A new one cuts the last one off.</summary>
    public void Click(string name, float volume)
    {
        if (output.Playing(Menu))
        {
            output.Stop(Menu);
        }

        output.Start(Menu, name, 1f, volume * Master, volume * Master, false);
    }

    /// <summary>
    /// Fade a looping tune in within two seconds, or out a little faster. It keeps playing while the rest is held.
    /// Another tune waits until the last one has faded out.
    /// </summary>
    public void Play(string tune, bool isWanted, float volume, float seconds)
    {
        if (_music == 0f)
        {
            _tune = tune;
        }

        isWanted &= tune == _tune;
        float dt = Math.Clamp(seconds, 0f, 0.05f);
        _music = Math.Clamp(_music + (isWanted ? dt / 2f : -dt / 1.2f), 0f, 1f);
        float level = _music * volume * Master;
        if (_music == 0f)
        {
            if (output.Playing(Music))
            {
                output.Stop(Music);
            }
        }
        else if (output.Playing(Music))
        {
            output.SetGain(Music, level, level);
        }
        else
        {
            output.Start(Music, _tune, 1f, level, level, true);
        }
    }

    /// <summary>Hold everything but music and menus where it is, or let it go on.</summary>
    public void Hold(bool isHeld)
    {
        for (int i = 0; i < Slots; i++)
        {
            if (i is not (Music or Menu))
            {
                output.Hold(i, isHeld);
            }
        }
    }

    /// <summary>Cancel queued speech and all playing clips but music and menus.</summary>
    public void Reset()
    {
        _lines.Clear();
        Duck = 1f;
        for (int i = 0; i < Slots; i++)
        {
            if (i is not (Music or Menu))
            {
                output.Stop(i);
            }
        }
    }
}
