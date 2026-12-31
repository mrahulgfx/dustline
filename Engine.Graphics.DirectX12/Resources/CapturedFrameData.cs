namespace Dustline.Engine.Graphics.DirectX12.Resources;

/// <summary>
/// CPU-accessible RGBA8 pixel buffer read back from a rendered DirectX 12 swap-chain backbuffer.
/// </summary>
public sealed class CapturedFrameData
{
    /// <summary>Initializes a captured RGBA8 frame buffer.</summary>
    public CapturedFrameData(int width, int height, byte[] rgbaPixels)
    {
        Width = width;
        Height = height;
        RgbaPixels = rgbaPixels;
    }

    /// <summary>Image width in pixels.</summary>
    public int Width { get; }

    /// <summary>Image height in pixels.</summary>
    public int Height { get; }

    /// <summary>Tightly packed top-down RGBA8 pixel bytes (<c>Width * Height * 4</c>).</summary>
    public byte[] RgbaPixels { get; }
}
