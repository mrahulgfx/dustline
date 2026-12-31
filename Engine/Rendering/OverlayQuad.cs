using System.Numerics;
using System.Runtime.InteropServices;

namespace Dustline.Engine.Rendering;

/// <summary>What an <see cref="OverlayQuad"/> looks like. The numbers match <c>Shaders/Overlay/Overlay.hlsl</c>.</summary>
public enum OverlayKind : uint
{
    /// <summary>A box, or with round corners up to a disc. With a border width only its outline.</summary>
    Shape = 0,

    /// <summary>A letter from the font's picture.</summary>
    Glyph = 1,

    /// <summary>A triangle that points up before it is turned.</summary>
    Triangle = 2
}

/// <summary>
/// A flat piece of the HUD or a menu, in pixels from the top left. 64 bytes, the same as one matrix, so it travels in
/// the same per-frame buffers.
/// </summary>
/// <param name="Middle">Middle in pixels.</param>
/// <param name="Half">Half the width and height in pixels.</param>
/// <param name="Picture">
/// For a letter its place in the font's picture: left, top, right, bottom from 0 to 1. For everything else a circle that
/// cuts it off: middle X, middle Y and radius in pixels, with a radius of 0 for none.
/// </param>
/// <param name="Color">Colour as the screen shows it, and opacity.</param>
/// <param name="CornerRadius">Radius of the corners in pixels.</param>
/// <param name="Border">Width of the outline in pixels, or 0 to fill the shape.</param>
/// <param name="Turn">Clockwise turn in radians.</param>
/// <param name="Kind">What it looks like.</param>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct OverlayQuad(
    Vector2 Middle,
    Vector2 Half,
    Vector4 Picture,
    Vector4 Color,
    float CornerRadius,
    float Border,
    float Turn,
    OverlayKind Kind);
