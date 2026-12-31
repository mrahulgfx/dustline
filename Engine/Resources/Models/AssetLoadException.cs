namespace Dustline.Engine.Resources.Models;

/// <summary>
/// Exception thrown when a 3D model, material, or texture asset fails validation or uses an unsupported feature.
/// </summary>
public sealed class AssetLoadException : Exception
{
    /// <summary>
    /// Creates a descriptive asset load diagnostic containing the asset path, mesh/material identifier,
    /// missing or unsupported feature, and reason.
    /// </summary>
    public AssetLoadException(
        string assetPath,
        string elementIdentifier,
        string feature,
        string reason,
        Exception? innerException = null)
        : base($"Asset load failed in '{assetPath}' [{elementIdentifier}] ({feature}): {reason}", innerException)
    {
        AssetPath = assetPath;
        ElementIdentifier = elementIdentifier;
        Feature = feature;
        Reason = reason;
    }

    /// <summary>Path or identifier of the asset file.</summary>
    public string AssetPath { get; }

    /// <summary>Specific mesh, node, primitive, material, or texture name inside the asset.</summary>
    public string ElementIdentifier { get; }

    /// <summary>Missing, malformed, or unsupported feature involved in the failure.</summary>
    public string Feature { get; }

    /// <summary>Human-readable reason for the failure.</summary>
    public string Reason { get; }
}
