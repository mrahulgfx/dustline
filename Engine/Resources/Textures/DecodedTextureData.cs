namespace Dustline.Engine.Resources.Textures;

/// <summary>
/// Immutable mipmap chain, plain or block-compressed, ready for DirectX 12 texture upload.
/// </summary>
public sealed class DecodedTextureData
{
    /// <summary>
    /// Creates a validated decoded texture with one or more mip levels.
    /// </summary>
    public DecodedTextureData(
        string key,
        int width,
        int height,
        TextureColorSpace colorSpace,
        IReadOnlyList<TextureMipLevel> mipLevels,
        TextureEncoding encoding = TextureEncoding.Rgba8)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(mipLevels);
        if (width < 1 || height < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Texture dimensions must be positive.");
        }

        if (mipLevels.Count == 0)
        {
            throw new ArgumentException("Texture must contain at least one mip level.", nameof(mipLevels));
        }

        Key = key;
        Width = width;
        Height = height;
        ColorSpace = colorSpace;
        MipLevels = mipLevels;
        Encoding = encoding;

        long bytes = 0;
        for (int i = 0; i < mipLevels.Count; i++)
        {
            bytes += mipLevels[i].Bytes.Length;
        }

        TotalSizeBytes = bytes;
    }

    /// <summary>Cache key identifying this texture and colour space.</summary>
    public string Key { get; }

    /// <summary>Top-level (Mip 0) width in pixels.</summary>
    public int Width { get; }

    /// <summary>Top-level (Mip 0) height in pixels.</summary>
    public int Height { get; }

    /// <summary>Required GPU sampling colour space (sRGB vs Linear).</summary>
    public TextureColorSpace ColorSpace { get; }

    /// <summary>Layout of the bytes in every mip level.</summary>
    public TextureEncoding Encoding { get; }

    /// <summary>Ordered mip chain starting at Mip 0 down to 1x1.</summary>
    public IReadOnlyList<TextureMipLevel> MipLevels { get; }

    /// <summary>Total byte footprint across all mip levels.</summary>
    public long TotalSizeBytes { get; }
}
