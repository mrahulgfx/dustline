using Dustline.Engine.Resources.Models;
using StbImageSharp;

namespace Dustline.Engine.Resources.Textures;

/// <summary>
/// Decodes PNG and JPEG texture streams or files into mipmapped RGBA8 <see cref="DecodedTextureData"/>
/// using <c>StbImageSharp</c> with zero platform/GDI+ dependencies.
/// </summary>
public static class ImageTextureDecoder
{
    /// <summary>
    /// Decodes an image file from disk and builds its full RGBA8 mipmap chain.
    /// </summary>
    public static DecodedTextureData DecodeFromFile(string filePath, SemanticTextureSlot slot, string? cacheKey = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
        {
            throw new AssetLoadException(filePath, Path.GetFileName(filePath), "TextureFile", "Texture file does not exist.");
        }

        byte[] encodedBytes = File.ReadAllBytes(filePath);
        string key = cacheKey ?? $"{filePath}#{SemanticTextureColorSpace.GetColorSpace(slot)}";
        return DecodeFromMemory(encodedBytes, key, filePath, slot);
    }

    /// <summary>
    /// Decodes in-memory PNG or JPEG bytes (such as embedded GLB buffer views) and builds a full mipmap chain.
    /// </summary>
    public static DecodedTextureData DecodeFromMemory(
        ReadOnlySpan<byte> encodedBytes,
        string cacheKey,
        string diagnosticAssetPath,
        SemanticTextureSlot slot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheKey);

        if (encodedBytes.IsEmpty)
        {
            throw new AssetLoadException(diagnosticAssetPath, cacheKey, "ImageDecode", "Encoded image payload is empty.");
        }

        ImageResult decoded;
        try
        {
            // StbImageSharp expects a byte[] or Stream; copy the span only during one-time asset load.
            decoded = ImageResult.FromMemory(encodedBytes.ToArray(), ColorComponents.RedGreenBlueAlpha);
        }
        catch (Exception exception)
        {
            throw new AssetLoadException(
                diagnosticAssetPath,
                cacheKey,
                "ImageDecode",
                $"Failed to decode PNG/JPEG image: {exception.Message}",
                exception);
        }

        if (decoded.Width < 1 || decoded.Height < 1 || decoded.Data is null)
        {
            throw new AssetLoadException(diagnosticAssetPath, cacheKey, "ImageDecode", "Decoded image dimensions are invalid.");
        }

        TextureColorSpace colorSpace = SemanticTextureColorSpace.GetColorSpace(slot);
        return MipChainGenerator.BuildWithMips(cacheKey, decoded.Width, decoded.Height, decoded.Data, colorSpace);
    }

    /// <summary>
    /// Decodes a standalone greyscale/RGB ambient-occlusion map and packs its red channel into a neutral
    /// glTF ORM texture (<c>R = AO, G = 255, B = 255</c>) when no separate metallic-roughness texture exists.
    /// </summary>
    public static DecodedTextureData DecodeStandaloneOcclusionAsOrm(
        ReadOnlySpan<byte> encodedBytes,
        string cacheKey,
        string diagnosticAssetPath)
    {
        ImageResult decoded;
        try
        {
            decoded = ImageResult.FromMemory(encodedBytes.ToArray(), ColorComponents.RedGreenBlueAlpha);
        }
        catch (Exception exception)
        {
            throw new AssetLoadException(
                diagnosticAssetPath,
                cacheKey,
                "OcclusionDecode",
                $"Failed to decode standalone occlusion image: {exception.Message}",
                exception);
        }

        byte[] pixels = decoded.Data;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            // Keep R = AO, set G = 255 (1.0 roughness multiplier) and B = 255 (1.0 metallic multiplier).
            pixels[i + 1] = 255;
            pixels[i + 2] = 255;
            pixels[i + 3] = 255;
        }

        return MipChainGenerator.BuildWithMips(cacheKey, decoded.Width, decoded.Height, pixels, TextureColorSpace.Linear);
    }
}
