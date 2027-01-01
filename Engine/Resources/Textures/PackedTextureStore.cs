using System.Security.Cryptography;
using System.Text;

namespace Dustline.Engine.Resources.Textures;

/// <summary>
/// Keeps packed textures in a folder. Unpacking a picture and packing it for the graphics card takes many times as long
/// as reading the result, and every mission needs the same soldiers, guns and vehicles again.
/// </summary>
public static class PackedTextureStore
{
    // Raise it after every change of BlockCompressor or MipChainGenerator, or old results stay in use.
    private const int Version = 1;
    private const int MostMips = 16;
    private const int LargestSide = 16384;

    /// <summary>Where they are kept. Null keeps none, which is how tests and the editor run.</summary>
    public static string? Folder { get; set; }

    /// <summary>A packed texture, from the folder or made now.</summary>
    /// <param name="key">Names the picture by what is in it, so that a changed picture is another one.</param>
    /// <param name="slot">What it is for.</param>
    /// <param name="decode">Unpacks the picture when the folder does not have it.</param>
    public static DecodedTextureData Take(string key, SemanticTextureSlot slot, Func<DecodedTextureData> decode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(decode);
        if (Folder is not string folder)
        {
            return decode();
        }

        string path = Path.Combine(folder, $"{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{Version}|{slot}|{key}")))[..40]}.tex");
        if (Read(path, key) is DecodedTextureData kept)
        {
            return kept;
        }

        DecodedTextureData packed = BlockCompressor.Compress(decode(), slot);
        Write(path, packed);
        return packed;
    }

    private static DecodedTextureData? Read(string path, string key)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var file = new BinaryReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16));
            (int version, int width, int height, int space, int encoding, int mips) =
                (file.ReadInt32(), file.ReadInt32(), file.ReadInt32(), file.ReadInt32(), file.ReadInt32(), file.ReadInt32());
            if (version != Version || width is < 1 or > LargestSide || height is < 1 or > LargestSide || mips is < 1 or > MostMips
                || !Enum.IsDefined((TextureColorSpace)space) || !Enum.IsDefined((TextureEncoding)encoding))
            {
                return null;
            }

            var levels = new TextureMipLevel[mips];
            for (int i = 0; i < mips; i++)
            {
                (int across, int down, int length) = (file.ReadInt32(), file.ReadInt32(), file.ReadInt32());
                if (length != SizeOf((TextureEncoding)encoding, across, down) || length > file.BaseStream.Length - file.BaseStream.Position)
                {
                    return null;
                }

                var bytes = GC.AllocateUninitializedArray<byte>(length);
                file.BaseStream.ReadExactly(bytes);
                levels[i] = new TextureMipLevel(across, down, bytes);
            }

            return new DecodedTextureData(key, width, height, (TextureColorSpace)space, levels, (TextureEncoding)encoding);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Unreadable or cut short: it is made again.
            return null;
        }
    }

    private static void Write(string path, DecodedTextureData texture)
    {
        // Two models that load side by side may share a picture, and the game may end at any moment: whole files only.
        string half = $"{path}.{Guid.NewGuid():N}";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = new BinaryWriter(new FileStream(half, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16)))
            {
                foreach (int value in (ReadOnlySpan<int>)[Version, texture.Width, texture.Height, (int)texture.ColorSpace, (int)texture.Encoding, texture.MipLevels.Count])
                {
                    file.Write(value);
                }

                foreach (TextureMipLevel level in texture.MipLevels)
                {
                    file.Write(level.Width);
                    file.Write(level.Height);
                    file.Write(level.Bytes.Length);
                    file.Write(level.Bytes);
                }
            }

            File.Move(half, path, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A folder nobody may write to only costs time.
            try
            {
                File.Delete(half);
            }
            catch (Exception second) when (second is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private static long SizeOf(TextureEncoding encoding, int width, int height) => width is < 1 or > LargestSide || height is < 1 or > LargestSide ? -1
        : encoding == TextureEncoding.Rgba8 ? width * 4L * height
        : (width + 3L) / 4L * ((height + 3L) / 4L) * BlockCompressor.BytesPerBlock(encoding);
}
