namespace Dustline.Engine.Resources.Textures;

/// <summary>
/// Builds complete RGBA8 mipmap chains to prevent distant texture shimmering and provides neutral
/// 1x1 fallback textures so missing material maps never render black, flat-lit, or mirror-shiny.
/// </summary>
public static class MipChainGenerator
{
    /// <summary>
    /// Generates a full 2x2 box-filtered mip chain from Mip 0 RGBA8 pixels down to 1x1.
    /// </summary>
    public static DecodedTextureData BuildWithMips(
        string key,
        int width,
        int height,
        byte[] mip0Rgba,
        TextureColorSpace colorSpace)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(mip0Rgba);

        if (width < 1 || height < 1 || mip0Rgba.Length != width * height * 4)
        {
            throw new ArgumentException(
                $"Invalid Mip 0 buffer length {mip0Rgba.Length} for {width}x{height} RGBA8 texture '{key}'.",
                nameof(mip0Rgba));
        }

        var levels = new List<TextureMipLevel>(12)
        {
            new(width, height, mip0Rgba)
        };

        byte[] currentPixels = mip0Rgba;
        int currentW = width;
        int currentH = height;

        while (currentW > 1 || currentH > 1)
        {
            int nextW = Math.Max(1, currentW / 2);
            int nextH = Math.Max(1, currentH / 2);
            byte[] nextPixels = new byte[nextW * nextH * 4];

            for (int y = 0; y < nextH; y++)
            {
                int srcY0 = (y * 2) * currentW * 4;
                int srcY1 = Math.Min((y * 2) + 1, currentH - 1) * currentW * 4;

                for (int x = 0; x < nextW; x++)
                {
                    int srcX0 = (x * 2) * 4;
                    int srcX1 = Math.Min((x * 2) + 1, currentW - 1) * 4;
                    int dstOffset = ((y * nextW) + x) * 4;

                    for (int channel = 0; channel < 4; channel++)
                    {
                        int sum = currentPixels[srcY0 + srcX0 + channel]
                            + currentPixels[srcY0 + srcX1 + channel]
                            + currentPixels[srcY1 + srcX0 + channel]
                            + currentPixels[srcY1 + srcX1 + channel];

                        nextPixels[dstOffset + channel] = (byte)((sum + 2) >> 2);
                    }
                }
            }

            levels.Add(new TextureMipLevel(nextW, nextH, nextPixels));
            currentPixels = nextPixels;
            currentW = nextW;
            currentH = nextH;
        }

        return new DecodedTextureData(key, width, height, colorSpace, levels);
    }

    /// <summary>Neutral 1x1 white sRGB base colour fallback <c>(255, 255, 255, 255)</c>.</summary>
    public static DecodedTextureData CreateWhiteBaseColorFallback() =>
        CreateSinglePixel("__fallback_white_srgb", 255, 255, 255, 255, TextureColorSpace.Srgb);

    /// <summary>Neutral 1x1 flat tangent-space normal fallback <c>(128, 128, 255, 255)</c> -> <c>(0, 0, +1)</c>.</summary>
    public static DecodedTextureData CreateFlatNormalFallback() =>
        CreateSinglePixel("__fallback_flat_normal", 128, 128, 255, 255, TextureColorSpace.Linear);

    /// <summary>
    /// Neutral 1x1 glTF ORM fallback: <c>R=255</c> (white AO = 1.0, never black!),
    /// <c>G=255</c> (1.0 multiplier for material roughness factor), <c>B=255</c> (1.0 multiplier for material metallic factor).
    /// </summary>
    public static DecodedTextureData CreateNeutralOrmFallback() =>
        CreateSinglePixel("__fallback_neutral_orm", 255, 255, 255, 255, TextureColorSpace.Linear);

    /// <summary>Neutral 1x1 black sRGB emissive fallback <c>(0, 0, 0, 255)</c>.</summary>
    public static DecodedTextureData CreateBlackEmissiveFallback() =>
        CreateSinglePixel("__fallback_black_emissive", 0, 0, 0, 255, TextureColorSpace.Srgb);

    private static DecodedTextureData CreateSinglePixel(
        string key,
        byte r,
        byte g,
        byte b,
        byte a,
        TextureColorSpace colorSpace) =>
        new(key, 1, 1, colorSpace, [new TextureMipLevel(1, 1, [r, g, b, a])]);
}
