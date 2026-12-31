using System.Numerics;

namespace Dustline.Game.UI;

/// <summary>The approved colours of the Rust game's HUD, as the screen shows them.</summary>
internal static class Palette
{
    public static readonly Vector4 White = Vector4.One;
    public static readonly Vector4 Gold = new(1f, 0.745f, 0.208f, 1f);
    public static readonly Vector4 Red = new(1f, 0.388f, 0.278f, 1f);
    public static readonly Vector4 Ink = new(0.027f, 0.067f, 0.094f, 1f);
    public static readonly Vector4 Track = new(1f, 1f, 1f, 0.27f);
}
