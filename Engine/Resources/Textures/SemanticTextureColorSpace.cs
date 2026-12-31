namespace Dustline.Engine.Resources.Textures;

/// <summary>
/// Enforces authoritative GPU colour-space mapping for each <see cref="SemanticTextureSlot"/>.
/// </summary>
public static class SemanticTextureColorSpace
{
    /// <summary>Returns the required GPU <see cref="TextureColorSpace"/> for <paramref name="slot"/>.</summary>
    public static TextureColorSpace GetColorSpace(SemanticTextureSlot slot) => slot switch
    {
        SemanticTextureSlot.BaseColor => TextureColorSpace.Srgb,
        SemanticTextureSlot.Emissive => TextureColorSpace.Srgb,
        SemanticTextureSlot.Normal => TextureColorSpace.Linear,
        SemanticTextureSlot.MetallicRoughnessOrm => TextureColorSpace.Linear,
        SemanticTextureSlot.Occlusion => TextureColorSpace.Linear,
        _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "Unknown semantic texture slot.")
    };
}
