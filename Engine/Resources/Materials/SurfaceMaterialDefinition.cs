using System.Numerics;

namespace Dustline.Engine.Resources.Materials;

/// <summary>
/// Portable PBR-ready material definition bridging glTF 2.0 materials, shared Dustline environment
/// finishes, and Phase 3/4 DirectX 12 shaders.
/// </summary>
public sealed record SurfaceMaterialDefinition
{
    /// <summary>Logical material name (for example <c>concrete</c> or <c>military_crate_m_01</c>).</summary>
    public required string Name { get; init; }

    /// <summary>Linear RGBA base colour multiplier (default <c>(1, 1, 1, 1)</c>).</summary>
    public Vector4 BaseColorFactor { get; init; } = Vector4.One;

    /// <summary>Metallic multiplier in [0, 1] (multiplied by ORM blue channel).</summary>
    public float MetallicFactor { get; init; } = 0.0f;

    /// <summary>Perceptual roughness multiplier in [0.04, 1] (multiplied by ORM green channel).</summary>
    public float RoughnessFactor { get; init; } = 0.85f;

    /// <summary>Normal-map XY perturbation scale.</summary>
    public float NormalScale { get; init; } = 1.0f;

    /// <summary>Ambient occlusion strength in [0, 1] (<c>lerp(1.0, orm.r, OcclusionStrength)</c>).</summary>
    public float OcclusionStrength { get; init; } = 1.0f;

    /// <summary>Linear RGB emissive colour / intensity.</summary>
    public Vector3 EmissiveFactor { get; init; } = Vector3.Zero;

    /// <summary>Alpha handling mode (Opaque, Mask, Blend).</summary>
    public AlphaRenderMode AlphaMode { get; init; } = AlphaRenderMode.Opaque;

    /// <summary>Alpha threshold used when <see cref="AlphaMode"/> is <see cref="AlphaRenderMode.Mask"/>.</summary>
    public float AlphaCutoff { get; init; } = 0.5f;

    /// <summary>Disables backface culling and flips back-facing normals in the pixel shader when <c>true</c>.</summary>
    public bool DoubleSided { get; init; }

    /// <summary>Indicates whether the material explicitly links an AO channel inside <see cref="OrmTextureKey"/>.</summary>
    public bool HasOcclusionInOrm { get; init; }

    /// <summary>How strongly sand, streaks and stains break up the surface, in [0, 1].</summary>
    public float Weathering { get; init; }

    /// <summary>Sideways sway in meters of a point one meter above the root, for plants in the wind.</summary>
    public float WindSwayMeters { get; init; }

    /// <summary>Belongs to a person: what has the colour of skin on it is lit like skin.</summary>
    public bool MayShowSkin { get; init; }

    /// <summary>Optional sRGB paving layer. Vertex alpha holds the distance to the road's edge.</summary>
    public string? OverlayTextureKey { get; init; }

    /// <summary>Tangent-space normal map of the paving layer.</summary>
    public string? OverlayNormalTextureKey { get; init; }

    /// <summary>Cache key or relative asset path for the sRGB BaseColor texture, or <c>null</c> for neutral white fallback.</summary>
    public string? BaseColorTextureKey { get; init; }

    /// <summary>Cache key or relative asset path for the Linear tangent-space Normal map, or <c>null</c> for flat normal fallback.</summary>
    public string? NormalTextureKey { get; init; }

    /// <summary>Cache key or relative asset path for the Linear glTF ORM texture (R=AO, G=Roughness, B=Metallic), or <c>null</c> for neutral fallback.</summary>
    public string? OrmTextureKey { get; init; }

    /// <summary>Cache key or relative asset path for the sRGB Emissive texture, or <c>null</c> for black fallback.</summary>
    public string? EmissiveTextureKey { get; init; }

    /// <summary>Default neutral matte material used when a primitive specifies no glTF material.</summary>
    public static SurfaceMaterialDefinition CreateDefault(string name = "Default") =>
        new() { Name = name };
}
