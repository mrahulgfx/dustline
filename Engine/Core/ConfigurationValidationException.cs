namespace Dustline.Engine.Core;

/// <summary>
/// Exception thrown when a configuration file is missing, unreadable, malformed, or fails validation.
/// </summary>
public sealed class ConfigurationValidationException : Exception
{
    /// <summary>
    /// Initializes a new configuration validation error with diagnostic file, field, and reason context.
    /// </summary>
    /// <param name="filePath">Path to the configuration file that failed validation.</param>
    /// <param name="fieldName">Field or section name that failed validation, or <c>$</c> for file-level errors.</param>
    /// <param name="reason">Human-readable explanation of why the value is invalid.</param>
    /// <param name="innerException">Optional underlying exception (for example a JSON parse failure).</param>
    public ConfigurationValidationException(
        string filePath,
        string fieldName,
        string reason,
        Exception? innerException = null)
        : base($"Configuration error in '{filePath}' at field '{fieldName}': {reason}", innerException)
    {
        FilePath = filePath;
        FieldName = fieldName;
        Reason = reason;
    }

    /// <summary>Path to the offending configuration file.</summary>
    public string FilePath { get; }

    /// <summary>Name of the offending field or <c>$</c> for file-level errors.</summary>
    public string FieldName { get; }

    /// <summary>Human-readable reason why validation failed.</summary>
    public string Reason { get; }
}
