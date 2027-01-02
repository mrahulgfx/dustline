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
    private SoundCues _sounds = null!;
    private readonly IAudioOutput? _output;
    private readonly AudioMixer? _mixer;
    private long _last = Stopwatch.GetTimestamp();
    private int _generation;
    private float _shelter;
    private readonly PlayerSettings? _settings;
    private bool _isPaused;
    private string _air = "wind";
    private float _airVolume = 0.25f;
    private const float MenuVolume = 0.5f;

    /// <summary>Whether the menus have the tune from Google Flow. Without it they play the older one.</summary>
    internal bool HasScore { get; init; }

    private readonly AudioConfig _config;

    internal GameAudio(OutpostSession session, AudioConfig config, Func<IAudioOutput>? open = null, PlayerSettings? settings = null)
    {
        _settings = settings;
        _config = config;
        string directory = Path.Combine(OutpostAssets.Root, "Audio");
        HasScore = File.Exists(Path.Combine(directory, "music_game.ogg"));
        Follow(session);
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

    /// <summary>Listens to another session from now on.</summary>
    internal void Follow(OutpostSession session)
    {
        string directory = Path.Combine(OutpostAssets.Root, "Audio");
        _sounds = session.Combat!.Sounds;
        _sounds.Rooms = session.Level.Environment.Rooms;
        // Each about as far below the voices as the wind of the first mission. The rain may be heard a little more.
        (_air, _airVolume) = session.Level.Environment switch
        {
            { Rain: > 0f } => ("rain", 0.12f),
            { Snowfall: > 0f } => ("air_snow", 0.25f),
            { WaterMeters: > -1f and < 1f } => ("air_coast", 0.15f),
            _ => ("wind", 0.25f)
        };
        // Runtime audio is distributed separately from the source checkout.
        _sounds.HasIndoorRifle = File.Exists(Path.Combine(directory, "flow_indoor.ogg"));
        _sounds.HasGoshawkReports = File.Exists(Path.Combine(directory, "goshawk_close.ogg"))
            && File.Exists(Path.Combine(directory, "goshawk_distant.ogg"))
            && File.Exists(Path.Combine(directory, "goshawk_indoor.ogg"));
        // The next frame begins in silence.
        _generation = _sounds.Generation - 1;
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
    /// <param name="hasMusic">Whether the title or a page that leads from it is up. Only they have a tune.</param>
    /// <param name="menuSound">What a menu has just been asked for, or null.</param>
    internal void Draw(in FirstPersonCamera camera, bool hasMusic = false, string? menuSound = null)
    {
        long now = Stopwatch.GetTimestamp();
        float seconds = (float)Stopwatch.GetElapsedTime(_last, now).TotalSeconds;
        _last = now;
        if (_mixer is not null && _settings is not null)
        {
            // Three sliders that leave each other alone. The game was mixed with effects and voices at 80 percent.
            _mixer.Master = 1f;
            _mixer.Effects = _config.EffectsVolume * _settings.Effects / 100f;
            _mixer.Voice = _config.VoiceVolume * _settings.Voices / 100f;
            _mixer.Play(HasScore ? "music_game" : "music_menu", hasMusic, _settings.Music / 100f, seconds);
            if (menuSound is not null)
            {
                _mixer.Click(menuSound, MenuVolume * _settings.Effects / 100f);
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
        if (_mixer.Update(seconds, _air, _airVolume * (1f - (0.75f * _shelter))))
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
