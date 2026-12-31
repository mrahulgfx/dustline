using System.Diagnostics;
using System.Numerics;
using Dustline.Engine.Audio;
using Dustline.Engine.Audio.XAudio2;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Game.Configuration;
using Dustline.Game.World;
using SharpGen.Runtime;

namespace Dustline.Game.Audio;

/// <summary>Consumes one session's fixed-step events at presentation time, even when output is unavailable.</summary>
internal sealed class GameAudio : IDisposable
{
    private readonly SoundCues _sounds;
    private readonly IAudioOutput? _output;
    private readonly AudioMixer? _mixer;
    private long _last = Stopwatch.GetTimestamp();
    private int _generation;
    private float _shelter;
    private bool _isPaused;

    internal GameAudio(OutpostSession session, AudioConfig config, Func<IAudioOutput>? open = null)
    {
        _sounds = session.Combat!.Sounds;
        _sounds.Rooms = session.Level.Environment.Rooms;
        try
        {
            _output = open is null ? new XAudioOutput(Path.Combine(OutpostAssets.Root, "Audio")) : open();
            _mixer = new AudioMixer(_output, config.MasterVolume, config.EffectsVolume, config.VoiceVolume);
        }
        catch (Exception error) when (error is SharpGenException or DllNotFoundException or InvalidOperationException or IOException)
        {
            Console.Error.WriteLine($"Audio disabled: {error.Message}");
        }
    }

    /// <summary>Holds every sound where it is, or lets them go on. A level started over in between begins in silence.</summary>
    internal void Pause(bool isPaused)
    {
        if (isPaused == _isPaused)
        {
            return;
        }

        _isPaused = isPaused;
        if (!isPaused)
        {
            _last = Stopwatch.GetTimestamp();
            StartOver();
        }

        _output?.Pause(isPaused);
    }

    internal void Draw(in FirstPersonCamera camera)
    {
        if (_isPaused)
        {
            return;
        }

        long now = Stopwatch.GetTimestamp();
        float seconds = (float)Stopwatch.GetElapsedTime(_last, now).TotalSeconds;
        _last = now;
        Drain(camera, seconds);
    }

    internal void Drain(in FirstPersonCamera camera, float seconds)
    {
        if (_mixer is null)
        {
            _sounds.Pending.Clear();
            return;
        }

        StartOver();
        Vector3 ear = camera.WorldPosition;
        Vector3 right = new(camera.RightHorizontal.X, 0f, camera.RightHorizontal.Y);
        foreach (var cue in _sounds.Pending)
        {
            if (cue.Radio)
            {
                _mixer.Speak(cue.Name, cue.Volume);
            }
            else
            {
                _mixer.Play(cue.Name, cue.Volume * SoundCues.Effects, cue.Speed, cue.At - ear, right, cue.Reach);
            }
        }

        _sounds.Pending.Clear();
        _shelter = Math.Clamp(_shelter + ((_sounds.Indoors(ear) ? 0.8f : -0.8f) * seconds), 0f, 1f);
        if (_mixer.Update(seconds, "wind", 0.25f * (1f - (0.75f * _shelter))))
        {
            _mixer.Play("radio", 0.25f * SoundCues.Effects, 1f, default, default, 0f);
        }
    }

    private void StartOver()
    {
        if (_mixer is not null && _generation != _sounds.Generation)
        {
            _generation = _sounds.Generation;
            _mixer.Reset();
            _shelter = 0f;
        }
    }

    public void Dispose() => _output?.Dispose();
}
