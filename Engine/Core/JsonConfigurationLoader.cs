using System.Text.Json;

namespace Dustline.Engine.Core;

/// <summary>
/// Single entry point for loading and validating JSON configuration files across the engine and game.
/// </summary>
public static class JsonConfigurationLoader
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>
    /// Loads a JSON file into <typeparamref name="T"/> and runs <paramref name="validate"/> before returning it.
    /// </summary>
    /// <typeparam name="T">Target configuration type.</typeparam>
    /// <param name="filePath">Absolute or working-directory-relative path to the JSON file.</param>
    /// <param name="validate">Validation callback receiving the deserialized value and <paramref name="filePath"/>.</param>
    /// <returns>The validated configuration object.</returns>
    /// <exception cref="ConfigurationValidationException">Thrown when the file is missing, invalid JSON, or fails validation.</exception>
    public static T Load<T>(string filePath, Action<T, string> validate) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(validate);

        if (!File.Exists(filePath))
        {
            throw new ConfigurationValidationException(filePath, "$", "Configuration file does not exist.");
        }

        T? parsed;
        try
        {
            using FileStream stream = File.OpenRead(filePath);
            parsed = JsonSerializer.Deserialize<T>(stream, SerializerOptions);
        }
        catch (JsonException exception)
        {
            string field = string.IsNullOrWhiteSpace(exception.Path) ? "$" : exception.Path;
            throw new ConfigurationValidationException(
                filePath,
                field,
                $"Invalid JSON syntax or type mismatch: {exception.Message}",
                exception);
        }
        catch (IOException exception)
        {
            throw new ConfigurationValidationException(
                filePath,
                "$",
                $"Failed to read configuration file: {exception.Message}",
                exception);
        }

        if (parsed is null)
        {
            throw new ConfigurationValidationException(filePath, "$", "Configuration JSON deserialized to null.");
        }

        validate(parsed, filePath);
        return parsed;
    }

    /// <summary>
    /// Loads a JSON configuration file if it exists; otherwise returns a validated default instance.
    /// </summary>
    /// <typeparam name="T">Target configuration type.</typeparam>
    /// <param name="filePath">Path to the optional JSON file.</param>
    /// <param name="createDefault">Factory producing default configuration when the file is absent.</param>
    /// <param name="validate">Validation callback executed when loading from disk.</param>
    /// <returns>The loaded configuration or validated defaults.</returns>
    public static T LoadOrDefault<T>(string filePath, Func<T> createDefault, Action<T, string> validate) where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(createDefault);
        ArgumentNullException.ThrowIfNull(validate);

        if (!File.Exists(filePath))
        {
            return createDefault();
        }

        return Load(filePath, validate);
    }
}
