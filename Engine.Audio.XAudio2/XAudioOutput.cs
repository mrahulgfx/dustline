using NVorbis;
using Vortice.Multimedia;
using Vortice.XAudio2;
using Vortice.XAudio2.Fx;
using static Vortice.XAudio2.XAudio2;

namespace Dustline.Engine.Audio.XAudio2;

/// <summary>One shared decoded buffer per file, reused by preallocated XAudio2 voices.</summary>
public sealed class XAudioOutput : IAudioOutput
{
    private const int Rate = 44100;
    private readonly IXAudio2 _engine = XAudio2Create();
    // An open place between hills: it comes back late, low and for more than a second.
    private static readonly ReverbI3DL2Parameters Surroundings = new()
    {
        WetDryMix = 100f,
        Room = 0,
        RoomHF = -1800,
        DecayTime = 1.6f,
        DecayHFRatio = 0.35f,
        Reflections = 300,
        ReflectionsDelay = 0.03f,
        Reverb = 300,
        ReverbDelay = 0.05f,
        Diffusion = 100f,
        Density = 100f,
        HFReference = 5000f
    };

    private readonly IXAudio2MasteringVoice _master;
    private readonly IXAudio2SubmixVoice _echo;
    private readonly IXAudio2SourceVoice[] _voices = new IXAudio2SourceVoice[AudioMixer.Slots];
    private readonly Dictionary<string, AudioBuffer> _clips = new(StringComparer.Ordinal);
    private readonly float[] _matrix = new float[4];
    private readonly float[] _echoes = new float[AudioMixer.Slots];

    public XAudioOutput(string directory)
    {
        try
        {
            _master = _engine.CreateMasteringVoice(2, Rate);
            using (var reverb = Fx.XAudio2CreateReverb())
            {
                _echo = _engine.CreateSubmixVoice(2, Rate, SubmixVoiceFlags.None, 0, [new EffectDescriptor(reverb, 2)]);
            }

            _echo.SetEffectParameters(0, Surroundings, false, 0).CheckError();
            VoiceSendDescriptor[] sends = [new() { OutputVoice = _master }, new() { OutputVoice = _echo }];
            var format = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 2);
            for (int i = 0; i < _voices.Length; i++)
            {
                _voices[i] = _engine.CreateSourceVoice(format, false);
                _voices[i].SetOutputVoices(sends).CheckError();
            }

            foreach (string file in Directory.EnumerateFiles(directory, "*.ogg"))
            {
                _clips.Add(Path.GetFileNameWithoutExtension(file), Decode(file));
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public static AudioBuffer Decode(string path)
    {
        using var reader = new VorbisReader(path);
        if (reader.SampleRate != Rate || reader.Channels is not (1 or 2) || reader.TotalSamples <= 0)
        {
            throw new InvalidDataException($"{path}: expected non-empty mono or stereo 44100 Hz Vorbis.");
        }

        int frames = checked((int)reader.TotalSamples);
        var buffer = new AudioBuffer(checked((uint)frames * 2 * sizeof(float)));
        try
        {
            Span<float> data = buffer.AsSpan<float>();
            int samples = frames * reader.Channels;
            int read = 0;
            while (read < samples)
            {
                int count = reader.ReadSamples(data[read..samples]);
                if (count == 0)
                {
                    throw new InvalidDataException($"{path}: incomplete Vorbis stream at sample {read}.");
                }

                read += count;
            }

            // One device format lets any idle voice play any clip.
            if (reader.Channels == 1)
            {
                for (int i = frames - 1; i >= 0; i--)
                {
                    data[2 * i] = data[(2 * i) + 1] = data[i];
                }
            }

            return buffer;
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
    }

    public bool Playing(int slot) => _voices[slot].State.BuffersQueued != 0;

    public void Start(int slot, string name, float speed, float left, float right, bool loop, float echo = 0f)
    {
        AudioBuffer buffer = _clips[name];
        buffer.LoopCount = loop ? (uint)LoopInfinite : 0;
        IXAudio2SourceVoice source = _voices[slot];
        source.SetFrequencyRatio(speed, 0).CheckError();
        _echoes[slot] = echo;
        SetGain(slot, left, right);
        source.SubmitSourceBuffer(buffer).CheckError();
        source.Start().CheckError();
    }

    public void SetGain(int slot, float left, float right)
    {
        _matrix[0] = left;
        _matrix[3] = right;
        _voices[slot].SetOutputMatrix(_master, 2, 2, _matrix).CheckError();
        _matrix[0] = left * _echoes[slot];
        _matrix[3] = right * _echoes[slot];
        _voices[slot].SetOutputMatrix(_echo, 2, 2, _matrix).CheckError();
    }

    public void Hold(int slot, bool isHeld)
    {
        if (isHeld)
        {
            _voices[slot].Stop().CheckError();
        }
        else if (Playing(slot))
        {
            _voices[slot].Start().CheckError();
        }
    }

    public void Stop(int slot)
    {
        _voices[slot].Stop().CheckError();
        _voices[slot].FlushSourceBuffers().CheckError();
    }

    public void Dispose()
    {
        foreach (var voice in _voices)
        {
            voice?.DestroyVoice();
            voice?.Dispose();
        }

        _echo?.DestroyVoice();
        _echo?.Dispose();
        _master?.DestroyVoice();
        _master?.Dispose();
        _engine.Dispose();
        foreach (var buffer in _clips.Values)
        {
            buffer.Dispose();
        }
    }
}
