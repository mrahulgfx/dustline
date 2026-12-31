using System.Numerics;

namespace Dustline.Engine.Scene;

/// <summary>
/// Data-driven placement of a flat signboard decal quad (<c>sign</c> record in level descriptors).
/// </summary>
/// <param name="SignIndex">Zero-based sign texture index (<c>sign0.png</c>..<c>sign6.png</c>).</param>
/// <param name="Position">Center position in world meters.</param>
/// <param name="WidthMeters">Horizontal quad width in meters.</param>
/// <param name="HeightMeters">Vertical quad height in meters.</param>
public readonly record struct SignPlacement(
    int SignIndex,
    Vector3 Position,
    float WidthMeters,
    float HeightMeters);
