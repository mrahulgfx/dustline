namespace Dustline.Engine.Resources.Textures;

/// <summary>
/// Semantic PBR material slots and their mandatory GPU colour-space rules.
/// </summary>
public enum SemanticTextureSlot
{
    /// <summary>Albedo / diffuse reflectance map (must be sampled as sRGB).</summary>
    BaseColor = 0,

    /// <summary>Tangent-space normal map (must be sampled as Linear).</summary>
    Normal = 1,

    /// <summary>glTF packed Occlusion (R) / Roughness (G) / Metallic (B) map (must be sampled as Linear).</summary>
    MetallicRoughnessOrm = 2,

    /// <summary>Standalone ambient occlusion map when separate from ORM (must be sampled as Linear).</summary>
    Occlusion = 3,

    /// <summary>Self-illumination / emissive map (must be sampled as sRGB).</summary>
    Emissive = 4
}
