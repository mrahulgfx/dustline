namespace Dustline.Editor;

/// <summary>One hand on a gun, as the panel shows it.</summary>
/// <param name="Label">What the panel calls it.</param>
/// <param name="FingersName">Its fingers in the file.</param>
/// <param name="Fingers">Spread, three bends and roll in degrees for thumb to little finger.</param>
/// <param name="OffsetName">Its palm in the file.</param>
/// <param name="Offset">Three millimeters and three degrees.</param>
public sealed record Hold(string Label, string FingersName, float[][] Fingers, string OffsetName, float[] Offset);
