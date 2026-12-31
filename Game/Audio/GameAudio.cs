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
    private readonly PlayerSettings? _settings;
    private bool _isPaused;
    private float _heat;
    private float _score = 1f;
    // Of the music setting. At half of it, under wind and steps, the owner did not hear the tune at all.
    private const float CalmScore = 0.8f;
    private const float FightScore = 1f;
    // Under a voice the tune steps back by six decibels, while everything else goes down by ten.
    private const float SpokenScore = 0.5f;
    private const float MenuVolume = 0.5f;

    /// <summary>Whether there is the tune that plays all the time. Without it the title has one of its own, and missions none.</summary>
    internal bool HasScore { get; init; }

    internal GameAudio(OutpostSession session, AudioConfig config, Func<IAudioOutput>? open = null, PlayerSettings? settings = null)
    {
        _settings = settings;
        _sounds = session.Combat!.Sounds;
        _sounds.Rooms = session.Level.Environment.Rooms;
        string directory = Path.Combine(OutpostAssets.Root, "Audio");
        // Runtime audio is distributed separately from the source checkout.
        _sounds.HasIndoorRifle = File.Exists(Path.Combine(directory, "flow_indoor.ogg"));
        HasScore = File.Exists(Path.Combine(directory, "music_game.ogg"));
        _sounds.HasGoshawkReports = File.Exists(Path.Combine(directory, "goshawk_close.ogg"))
            && File.Exists(Path.Combine(directory, "goshawk_distant.ogg"))
            && File.Exists(Path.Combine(directory, "goshawk_indoor.ogg"));
        try
        {
            _output = open is null ? new XAudioOutput(directory) : open();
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
            StartOver();
        }

        _mixer?.Hold(isPaused);
    }

    /// <summary>Sounds one frame.</summary>
    /// <param name="camera">The listener.</param>
    /// <param name="hasMusic">Whether the title is up, which has a tune.</param>
    /// <param name="isFight">Whether guards are after the player.</param>
    /// <param name="menuSound">What a menu has just been asked for, or null.</param>
    internal void Draw(in FirstPersonCamera camera, bool hasMusic = false, bool isFight = false, string? menuSound = null)
    {
        long now = Stopwatch.GetTimestamp();
        float seconds = (float)Stopwatch.GetElapsedTime(_last, now).TotalSeconds;
        _last = now;
        if (_mixer is not null && _settings is not null)
        {
            // The game was mixed at 80 percent.
            _mixer.Master = _settings.Volume / 100f;
            // It swells within two seconds and takes ten to calm down.
            _heat = Math.Clamp(_heat + (isFight ? seconds / 2f : -seconds / 10f), 0f, 1f);
            // The mixer brings the rest down to 0.3 while somebody speaks.
            float voice = float.Lerp(SpokenScore, 1f, (_mixer.Duck - 0.3f) / 0.7f);
            float wanted = hasMusic ? 1f : float.Lerp(CalmScore, FightScore, _heat) * voice;
            _score += Math.Clamp(wanted - _score, -seconds, seconds);
            _mixer.Play(HasScore ? "music_game" : "music_menu", hasMusic || HasScore, _settings.Music / 100f * _score, seconds);
            if (menuSound is not null)
            {
                _mixer.Click(menuSound, MenuVolume);
            }
        }

        if (!_isPaused)
        {
            Drain(camera, seconds);
        }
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
                _mixer.Speak(cue.Name, cue.Volume, !cue.IsNear);
            }
            else
            {
                _mixer.Play(cue.Name, cue.Volume * SoundCues.Effects, cue.Speed, cue.At - ear, right, cue.Reach, cue.Echo);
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
