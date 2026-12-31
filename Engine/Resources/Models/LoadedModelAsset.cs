using System.Numerics;
using Dustline.Engine.Animation;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Textures;

namespace Dustline.Engine.Resources.Models;

/// <summary>
/// CPU-loaded 3D model asset containing one or more LOD levels, model-space bounds,
/// and any embedded decoded textures extracted from the GLB container.
/// </summary>
public sealed class LoadedModelAsset
{
    /// <summary>
    /// Initializes a validated loaded model asset.
    /// </summary>
    public LoadedModelAsset(
        string assetPath,
        IReadOnlyList<ModelLodLevel> lodLevels,
        AxisAlignedBox localBounds,
        IReadOnlyDictionary<string, DecodedTextureData> embeddedTextures)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assetPath);
        ArgumentNullException.ThrowIfNull(lodLevels);
        ArgumentNullException.ThrowIfNull(embeddedTextures);

        if (lodLevels.Count == 0)
        {
            throw new ArgumentException($"Model '{assetPath}' must contain at least one LOD level.", nameof(lodLevels));
        }

        AssetPath = assetPath;
        LodLevels = lodLevels;
        LocalBounds = localBounds;
        EmbeddedTextures = embeddedTextures;
    }

    /// <summary>Source path or logical asset key.</summary>
    public string AssetPath { get; }

    /// <summary>The model's nodes, with the joints of its skin if it has one.</summary>
    public Skeleton? Skeleton { get; init; }

    /// <summary>Available LOD levels ordered from <c>LOD0</c> (highest detail) upward.</summary>
    public IReadOnlyList<ModelLodLevel> LodLevels { get; }

    /// <summary>Model-space bounding box enclosing <c>LOD0</c> in meters.</summary>
    public AxisAlignedBox LocalBounds { get; }

    /// <summary>Decoded mipmapped textures embedded inside the GLB keyed by texture cache key.</summary>
    public IReadOnlyDictionary<string, DecodedTextureData> EmbeddedTextures { get; private set; }

    /// <summary>Lets go of the decoded textures, once a renderer has its own copy.</summary>
    public void ReleaseTextures() => EmbeddedTextures = System.Collections.ObjectModel.ReadOnlyDictionary<string, DecodedTextureData>.Empty;

    /// <summary>
    /// Packs the textures its materials use for the graphics card, which the renderer would otherwise do itself while the
    /// picture stands still. May run on any thread.
    /// </summary>
    /// <param name="packed">What is packed already: the parts of a split model share their textures.</param>
    public void PackTextures(Dictionary<DecodedTextureData, DecodedTextureData> packed)
    {
        ArgumentNullException.ThrowIfNull(packed);
        var textures = new Dictionary<string, DecodedTextureData>(EmbeddedTextures);
        foreach (SurfaceMaterialDefinition material in LodLevels.SelectMany(level => level.Parts).Select(part => part.Material).Distinct())
        {
            Pack(material.BaseColorTextureKey, SemanticTextureSlot.BaseColor);
            Pack(material.NormalTextureKey, SemanticTextureSlot.Normal);
            Pack(material.OrmTextureKey, SemanticTextureSlot.MetallicRoughnessOrm);
            Pack(material.EmissiveTextureKey, SemanticTextureSlot.Emissive);
            Pack(material.OverlayTextureKey, SemanticTextureSlot.BaseColor);
            Pack(material.OverlayNormalTextureKey, SemanticTextureSlot.Normal);
        }

        EmbeddedTextures = textures;

        void Pack(string? key, SemanticTextureSlot slot)
        {
            // What is packed already comes back as it is.
            if (key is null || !textures.TryGetValue(key, out DecodedTextureData? texture))
            {
                return;
            }

            if (!packed.TryGetValue(texture, out DecodedTextureData? ready))
            {
                ready = BlockCompressor.Compress(texture, slot);
                packed.Add(texture, ready);
            }

            textures[key] = ready;
        }
    }

    /// <summary>Selects the appropriate LOD level for a given camera distance and distance thresholds.</summary>
    /// <returns>Selected <see cref="ModelLodLevel"/>, or <c>null</c> if beyond <paramref name="maxDistanceMeters"/>.</returns>
    public ModelLodLevel? SelectLod(
        float distanceMeters,
        float lod0MaxMeters = 16f,
        float lod1MaxMeters = 36f,
        float maxDistanceMeters = 400f)
    {
        int index = SelectLodIndex(LodLevels.Count, distanceMeters, lod0MaxMeters, lod1MaxMeters, maxDistanceMeters);
        return index < 0 ? null : LodLevels[index];
    }

    /// <summary>Chooses an uploaded LOD without retaining decoded model data. Negative means out of range.</summary>
    public static int SelectLodIndex(int count, float distanceMeters, float near = 16f, float middle = 36f, float far = 400f)
    {
        if (distanceMeters > far)
        {
            return -1;
        }
        return Math.Min(count - 1, distanceMeters <= near ? 0 : distanceMeters <= middle ? 1 : 2);
    }
    /// <summary>Transforms <see cref="LocalBounds"/> by a row-major world matrix into a world-space AABB.</summary>
    public AxisAlignedBox ComputeWorldBounds(in Matrix4x4 world)
    {
        Vector3 min = LocalBounds.Min;
        Vector3 max = LocalBounds.Max;

        Span<Vector3> corners =
        [
            new(min.X, min.Y, min.Z),
            new(max.X, min.Y, min.Z),
            new(min.X, max.Y, min.Z),
            new(max.X, max.Y, min.Z),
            new(min.X, min.Y, max.Z),
            new(max.X, min.Y, max.Z),
            new(min.X, max.Y, max.Z),
            new(max.X, max.Y, max.Z)
        ];

        Vector3 worldMin = new(float.PositiveInfinity);
        Vector3 worldMax = new(float.NegativeInfinity);

        for (int i = 0; i < corners.Length; i++)
        {
            Vector3 transformed = Vector3.Transform(corners[i], world);
            worldMin = Vector3.Min(worldMin, transformed);
            worldMax = Vector3.Max(worldMax, transformed);
        }

        return new AxisAlignedBox(worldMin, worldMax);
    }
}
