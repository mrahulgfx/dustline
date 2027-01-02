using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Dustline.Game.UI;

namespace Dustline.Game.Platform;

/// <summary>Hands a drawn arrow to Windows as the mouse pointer, which then follows the hand without waiting for a frame.</summary>
internal static class Pointer
{
    private const float Units = 26f;

    /// <param name="screenHeight">In pixels, so that it is as big as the rest of the menus.</param>
    /// <param name="isLit">Whether it lies on something to press.</param>
    public static Cursor Create(int screenHeight, bool isLit)
    {
        int size = (int)MathF.Round(Units * Canvas.ScaleFor(screenHeight));
        byte[] pixels = IconArt.DrawPointer(size, isLit).Rgba;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        }

        using var picture = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        BitmapData data = picture.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        picture.UnlockBits(data);

        // A bitmap becomes an icon, and an icon with a tip becomes a pointer.
        nint icon = picture.GetHicon();
        try
        {
            if (!GetIconInfo(icon, out IconInfo info))
            {
                return Cursors.Default;
            }

            info.IsIcon = false;
            info.TipX = info.TipY = (int)MathF.Round(size * 2f / 24f);
            nint pointer = CreateIconIndirect(ref info);
            _ = DeleteObject(info.Mask);
            _ = DeleteObject(info.Color);
            return pointer == 0 ? Cursors.Default : new Cursor(pointer);
        }
        finally
        {
            _ = DestroyIcon(icon);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IconInfo
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool IsIcon;
        public int TipX;
        public int TipY;
        public nint Mask;
        public nint Color;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetIconInfo(nint icon, out IconInfo info);

    [DllImport("user32.dll")]
    private static extern nint CreateIconIndirect(ref IconInfo info);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint icon);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint handle);
}
