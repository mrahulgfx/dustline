using System.Numerics;

namespace Dustline.Game.UI;

/// <summary>The approved colours of the Rust game's HUD and menus, as the screen shows them.</summary>
internal static class Palette
{
    public static readonly Vector4 White = Vector4.One;
    public static readonly Vector4 Gold = new(1f, 0.745f, 0.208f, 1f);
    public static readonly Vector4 Amber = new(1f, 0.639f, 0.02f, 1f);
    public static readonly Vector4 Orange = new(1f, 0.624f, 0.102f, 1f);
    public static readonly Vector4 Tomato = new(1f, 0.388f, 0.278f, 1f);
    public static readonly Vector4 Ink = new(0.067f, 0.098f, 0.11f, 1f);
    public static readonly Vector4 Pale = new(0.882f, 0.898f, 0.906f, 1f);
    public static readonly Vector4 Dim = new(0.64f, 0.69f, 0.72f, 1f);
    public static readonly Vector4 Night = new(0.012f, 0.014f, 0.018f, 1f);

    /// <summary>The same colour, less opaque.</summary>
    public static Vector4 Faded(this Vector4 color, float opacity) => color with { W = color.W * opacity };
}
