using System.Buffers.Binary;
using System.Numerics;

namespace Dustline.Engine.Resources.Textures;

/// <summary>
/// Packs decoded textures into blocks the GPU samples directly, at a quarter or an eighth of the memory.
/// </summary>
/// <remarks>Ported from <c>GameInRust/native/src/squeeze.rs</c>, with BC3 added for pictures with alpha.</remarks>
public static class BlockCompressor
{
    // Below this the savings are not worth any loss: signs, instruments and fallbacks stay exact.
    private const int SmallestWorthwhileSize = 256;
    private const int BlockSize = 4;

    /// <summary>
    /// Returns a compressed copy of <paramref name="source"/>, or <paramref name="source"/> itself if it is small
    /// or its size is not a multiple of four, which block formats require.
    /// </summary>
    /// <param name="source">An RGBA8 texture with its mipmaps.</param>
    /// <param name="slot">What the texture is for. Normal maps keep only X and Y; shaders work out Z.</param>
    public static DecodedTextureData Compress(DecodedTextureData source, SemanticTextureSlot slot)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Encoding != TextureEncoding.Rgba8 || Math.Max(source.Width, source.Height) < SmallestWorthwhileSize
            || source.Width % BlockSize != 0 || source.Height % BlockSize != 0)
        {
            return source;
        }

        TextureEncoding encoding = slot == SemanticTextureSlot.Normal ? TextureEncoding.Bc5
            : source.ColorSpace == TextureColorSpace.Srgb && HasAlpha(source.MipLevels[0].Bytes) ? TextureEncoding.Bc3
            : TextureEncoding.Bc1;
        return new DecodedTextureData(source.Key, source.Width, source.Height, source.ColorSpace,
            [.. source.MipLevels.Select(level => CompressLevel(level, encoding))], encoding);
    }

    /// <summary>Bytes in one 4x4 block of a compressed encoding.</summary>
    public static int BytesPerBlock(TextureEncoding encoding) => encoding switch
    {
        TextureEncoding.Bc1 => 8,
        TextureEncoding.Bc3 or TextureEncoding.Bc5 => 16,
        _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "Not a block encoding.")
    };

    private static bool HasAlpha(ReadOnlySpan<byte> rgba)
    {
        for (int i = 3; i < rgba.Length; i += 4)
        {
            if (rgba[i] < 255)
            {
                return true;
            }
        }

        return false;
    }

    private static TextureMipLevel CompressLevel(TextureMipLevel level, TextureEncoding encoding)
    {
        int blocksAcross = (level.Width + BlockSize - 1) / BlockSize;
        int blocksDown = (level.Height + BlockSize - 1) / BlockSize;
        int blockBytes = BytesPerBlock(encoding);
        var packed = new byte[blocksAcross * blocksDown * blockBytes];
        Parallel.For(0, blocksDown, row =>
        {
            Span<byte> pixels = stackalloc byte[BlockSize * BlockSize * 4];
            for (int column = 0; column < blocksAcross; column++)
            {
                ReadBlock(level, column * BlockSize, row * BlockSize, pixels);
                Span<byte> block = packed.AsSpan(((row * blocksAcross) + column) * blockBytes, blockBytes);
                switch (encoding)
                {
                    case TextureEncoding.Bc5:
                        PackChannel(pixels, 0, block);
                        PackChannel(pixels, 1, block[8..]);
                        break;
                    case TextureEncoding.Bc3:
                        PackChannel(pixels, 3, block);
                        PackColors(pixels, block[8..]);
                        break;
                    default:
                        PackColors(pixels, block);
                        break;
                }
            }
        });
        return new TextureMipLevel(level.Width, level.Height, packed);
    }

    // The smallest mipmaps are narrower than a block, so their last row and column repeat.
    private static void ReadBlock(in TextureMipLevel level, int left, int top, Span<byte> pixels)
    {
        for (int i = 0; i < BlockSize * BlockSize; i++)
        {
            int x = Math.Min(left + (i % BlockSize), level.Width - 1);
            int y = Math.Min(top + (i / BlockSize), level.Height - 1);
            level.Bytes.AsSpan(((y * level.Width) + x) * 4, 4).CopyTo(pixels[(i * 4)..]);
        }
    }

    /// <summary>Sixteen colours as two and the steps between them, along the line on which they differ most.</summary>
    private static void PackColors(ReadOnlySpan<byte> pixels, Span<byte> block)
    {
        Span<Vector3> colors = stackalloc Vector3[16];
        Vector3 mean = Vector3.Zero;
        for (int i = 0; i < 16; i++)
        {
            colors[i] = new Vector3(pixels[i * 4], pixels[(i * 4) + 1], pixels[(i * 4) + 2]);
            mean += colors[i] / 16f;
        }

        Vector3 axis = FindMainAxis(colors, mean);
        float low = float.PositiveInfinity;
        float high = float.NegativeInfinity;
        foreach (Vector3 color in colors)
        {
            float along = Vector3.Dot(color - mean, axis);
            low = MathF.Min(low, along);
            high = MathF.Max(high, along);
        }

        // A little inwards: the steps then lie nearer to most of the colours.
        float inset = (high - low) / 32f;
        ushort first = To565(mean + (axis * (high - inset)));
        ushort second = To565(mean + (axis * (low + inset)));
        if (first < second)
        {
            // The larger one first selects four steps instead of three and a hole.
            (first, second) = (second, first);
        }

        uint steps = 0;
        if (first != second)
        {
            Vector3 from = From565(first);
            Vector3 line = From565(second) - from;
            ReadOnlySpan<byte> order = [0, 2, 3, 1];
            for (int i = 0; i < 16; i++)
            {
                float t = Vector3.Dot(colors[i] - from, line) / line.LengthSquared();
                steps |= (uint)order[(int)Math.Clamp(MathF.Round(t * 3f), 0f, 3f)] << (2 * i);
            }
        }

        BinaryPrimitives.WriteUInt16LittleEndian(block, first);
        BinaryPrimitives.WriteUInt16LittleEndian(block[2..], second);
        BinaryPrimitives.WriteUInt32LittleEndian(block[4..], steps);
    }

    private static Vector3 FindMainAxis(ReadOnlySpan<Vector3> colors, Vector3 mean)
    {
        Vector3 red = Vector3.Zero;
        Vector3 green = Vector3.Zero;
        Vector3 blue = Vector3.Zero;
        foreach (Vector3 color in colors)
        {
            Vector3 offset = color - mean;
            red += offset * offset.X;
            green += offset * offset.Y;
            blue += offset * offset.Z;
        }

        // Repeated multiplication by the covariance turns any start towards its longest axis.
        Vector3 axis = Vector3.Normalize(new Vector3(0.9f, 1f, 0.7f));
        for (int i = 0; i < 4; i++)
        {
            var next = new Vector3(Vector3.Dot(red, axis), Vector3.Dot(green, axis), Vector3.Dot(blue, axis));
            if (next.LengthSquared() < 1e-6f)
            {
                break;
            }

            axis = Vector3.Normalize(next);
        }

        return axis;
    }

    private static ushort To565(Vector3 color)
    {
        Vector3 unit = Vector3.Clamp(color / 255f, Vector3.Zero, Vector3.One);
        return (ushort)(((int)MathF.Round(unit.X * 31f) << 11) | ((int)MathF.Round(unit.Y * 63f) << 5) | (int)MathF.Round(unit.Z * 31f));
    }

    private static Vector3 From565(ushort color) =>
        new Vector3((color >> 11) / 31f, ((color >> 5) & 63) / 63f, (color & 31) / 31f) * 255f;

    /// <summary>Sixteen values of one channel as the highest, the lowest and eight steps.</summary>
    private static void PackChannel(ReadOnlySpan<byte> pixels, int channel, Span<byte> block)
    {
        byte low = 255;
        byte high = 0;
        for (int i = channel; i < pixels.Length; i += 4)
        {
            low = Math.Min(low, pixels[i]);
            high = Math.Max(high, pixels[i]);
        }

        ulong steps = 0;
        if (high > low)
        {
            ReadOnlySpan<byte> order = [0, 2, 3, 4, 5, 6, 7, 1];
            for (int i = 0; i < 16; i++)
            {
                float t = (high - pixels[(i * 4) + channel]) / (float)(high - low);
                steps |= (ulong)order[(int)MathF.Round(t * 7f)] << (3 * i);
            }
        }

        BinaryPrimitives.WriteUInt64LittleEndian(block, high | ((ulong)low << 8) | (steps << 16));
    }
}
