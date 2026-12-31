using Dustline.Engine.Core;

namespace Dustline.Game.Configuration;

/// <summary>
/// Aggregates validated runtime configurations for graphics, input, and audio.
/// </summary>
public sealed class GameConfiguration
{
    private const string GraphicsFileName = "Graphics.json";
    private const string InputFileName = "Input.json";
    private const string AudioFileName = "Audio.json";

    public GameConfiguration(GraphicsConfig graphics, InputConfig input, AudioConfig audio)
    {
        Graphics = graphics ?? throw new ArgumentNullException(nameof(graphics));
        Input = input ?? throw new ArgumentNullException(nameof(input));
        Audio = audio ?? throw new ArgumentNullException(nameof(audio));
    }

    public GraphicsConfig Graphics { get; }
    public InputConfig Input { get; }
    public AudioConfig Audio { get; }

    public static GameConfiguration CreateDefault() =>
        new(new GraphicsConfig(), new InputConfig(), new AudioConfig());

    /// <summary>
    /// Loads configuration files from <paramref name="configDirectory"/>, falling back to validated defaults
    /// when individual files are absent.
    /// </summary>
    public static GameConfiguration LoadFromDirectory(string configDirectory) =>
        LoadCore(configDirectory, requireAllFiles: false);

    /// <summary>
    /// Loads and validates all configuration files strictly, failing if any file is missing or invalid.
    /// </summary>
    public static GameConfiguration LoadStrictFromDirectory(string configDirectory) =>
        LoadCore(configDirectory, requireAllFiles: true);

    private static GameConfiguration LoadCore(string configDirectory, bool requireAllFiles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);

        GraphicsConfig graphics = LoadConfig(
            configDirectory,
            GraphicsFileName,
            requireAllFiles,
            static () => new GraphicsConfig(),
            static (config, path) => config.Validate(path));

        InputConfig input = LoadConfig(
            configDirectory,
            InputFileName,
            requireAllFiles,
            static () => new InputConfig(),
            static (config, path) => config.Validate(path));

        AudioConfig audio = LoadConfig(
            configDirectory,
            AudioFileName,
            requireAllFiles,
            static () => new AudioConfig(),
            static (config, path) => config.Validate(path));

        return new GameConfiguration(graphics, input, audio);
    }

    private static T LoadConfig<T>(
        string configDirectory,
        string fileName,
        bool requireFile,
        Func<T> createDefault,
        Action<T, string> validate) where T : class
    {
        string filePath = Path.Combine(configDirectory, fileName);
        return requireFile
            ? JsonConfigurationLoader.Load(filePath, validate)
            : JsonConfigurationLoader.LoadOrDefault(filePath, createDefault, validate);
    }
}
