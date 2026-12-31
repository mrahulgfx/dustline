using Dustline.Engine.Core;

namespace Dustline.Game.Configuration;

/// <summary>
/// Audio mix configuration loaded from <c>Config/Audio.json</c>.
/// </summary>
public sealed class AudioConfig
{
    public float MasterVolume { get; init; } = 0.8f;
    public float EffectsVolume { get; init; } = 0.85f;
    public float VoiceVolume { get; init; } = 1.0f;
    public float MusicVolume { get; init; } = 0.6f;

    public void Validate(string filePath)
    {
        ValidateVolume(filePath, nameof(MasterVolume), MasterVolume);
        ValidateVolume(filePath, nameof(EffectsVolume), EffectsVolume);
        ValidateVolume(filePath, nameof(VoiceVolume), VoiceVolume);
        ValidateVolume(filePath, nameof(MusicVolume), MusicVolume);
    }

    private static void ValidateVolume(string filePath, string fieldName, float value)
    {
        if (!float.IsFinite(value) || value is < 0f or > 1f)
        {
            throw new ConfigurationValidationException(
                filePath,
                fieldName,
                $"Volume {value} must be finite and within [0.0, 1.0].");
        }
    }
}
