namespace Dustline.Engine.Resources.Textures;

/// <summary>
/// Single mipmap level. Its bytes are tightly packed pixels or 4x4 blocks, as the texture's
/// <see cref="DecodedTextureData.Encoding"/> says.
/// </summary>
public readonly record struct TextureMipLevel(int Width, int Height, byte[] Bytes);
