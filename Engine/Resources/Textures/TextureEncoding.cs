namespace Dustline.Engine.Resources.Textures;

/// <summary>How the bytes of a <see cref="TextureMipLevel"/> are laid out.</summary>
public enum TextureEncoding
{
    /// <summary>Four bytes per pixel, tightly packed.</summary>
    Rgba8 = 0,

    /// <summary>8 bytes per 4x4 block: opaque colour.</summary>
    Bc1 = 1,

    /// <summary>16 bytes per 4x4 block: colour with eight steps of alpha.</summary>
    Bc3 = 2,

    /// <summary>16 bytes per 4x4 block: two precise channels, for the X and Y of a normal map.</summary>
    Bc5 = 3
}
