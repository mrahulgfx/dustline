namespace Dustline.Engine.Resources.Textures;

/// <summary>
/// Identifies how GPU texture texels are encoded and sampled in shaders.
/// </summary>
public enum TextureColorSpace
{
    /// <summary>
    /// Perceptual sRGB encoding (<c>R8G8B8A8_UNorm_SRgb</c> / <c>BC1_UNorm_SRgb</c>).
    /// Hardware automatically linearizes samples on read. Required for BaseColor and Emissive maps.
    /// </summary>
    Srgb = 0,

    /// <summary>
    /// Linear data encoding (<c>R8G8B8A8_UNorm</c> / <c>BC5_UNorm</c>).
    /// Required for Normal, Metallic-Roughness (ORM), and Ambient Occlusion maps so data values are never gamma-warped.
    /// </summary>
    Linear = 1
}
