using Dustline.Engine.Core;
using Dustline.Engine.Rendering.Cameras;

namespace Dustline.Game.Configuration;

/// <summary>
/// Graphics and window configuration loaded from <c>Config/Graphics.json</c>.
/// </summary>
public sealed class GraphicsConfig
{
    /// <summary>Fills the whole main screen. The window size only counts without it.</summary>
    public bool Fullscreen { get; init; } = true;
    public int WindowWidth { get; init; } = 1152;
    public int WindowHeight { get; init; } = 648;
    public int TargetFrameRate { get; init; } = 60;
    public bool VerticalSync { get; init; } = true;
    public float HorizontalFocalScale { get; init; } = FirstPersonCamera.DefaultHorizontalFocalScale;

    public void Validate(string filePath)
    {
        if (WindowWidth is < 320 or > 7680)
        {
            throw new ConfigurationValidationException(
                filePath,
                nameof(WindowWidth),
                $"Value {WindowWidth} must be between 320 and 7680 pixels.");
        }

        if (WindowHeight is < 240 or > 4320)
        {
            throw new ConfigurationValidationException(
                filePath,
                nameof(WindowHeight),
                $"Value {WindowHeight} must be between 240 and 4320 pixels.");
        }

        if (TargetFrameRate is < 30 or > 360)
        {
            throw new ConfigurationValidationException(
                filePath,
                nameof(TargetFrameRate),
                $"Value {TargetFrameRate} must be between 30 and 360 FPS.");
        }

        if (!float.IsFinite(HorizontalFocalScale) || HorizontalFocalScale is <= 0.1f or > 4.0f)
        {
            throw new ConfigurationValidationException(
                filePath,
                nameof(HorizontalFocalScale),
                $"Value {HorizontalFocalScale} must be finite and within (0.1, 4.0].");
        }
    }
}
