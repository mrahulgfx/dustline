namespace Dustline.Engine.Resources.Materials;

/// <summary>
/// glTF 2.0 material alpha rendering mode.
/// </summary>
public enum AlphaRenderMode
{
    /// <summary>Fully opaque surface; alpha channel is ignored and depth writes are enabled.</summary>
    Opaque = 0,

    /// <summary>Binary alpha cutout (<c>clip(alpha - cutoff)</c>) for foliage, signs, and grates.</summary>
    Mask = 1,

    /// <summary>Translucent surface (Phase 3 renders translucent glass with tinted high-gloss Fresnel shading).</summary>
    Blend = 2
}
