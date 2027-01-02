using System.Numerics;
using Dustline.Engine.Graphics.DirectX12;
using Dustline.Engine.Graphics.DirectX12.Resources;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Game.UI;
using Dustline.Tests.Engine;
using Vortice.Mathematics;

namespace Dustline.Tests.Rendering;

internal static class OverlayTests
{
    public static void Register(TestRunner runner) =>
        runner.Run("DirectX12: the overlay draws shapes and letters where and how it should, over the scene", DrawsOnTop);

    private static void DrawsOnTop()
    {
        const int width = 640;
        const int height = 360;
        using var host = new Form { ClientSize = new System.Drawing.Size(width, height), ShowInTaskbar = false };
        string shaders = Path.Combine(AppContext.BaseDirectory, "Shaders");
        using var renderer = new DirectX12SceneRenderer(host.Handle, width, height, Path.Combine(shaders, "Geometry", "SolidGeometry.hlsl"), verticalSync: false);
        renderer.ClearColor = new Color4(0f, 0f, 0f, 1f);
        renderer.LoadOverlay(Path.Combine(shaders, "Overlay", "Overlay.hlsl"), HudTests.Sheet.Value.Picture);

        var canvas = new Canvas(HudTests.Sheet.Value);
        canvas.Begin(width, height);
        float units = 1f / canvas.Scale;
        canvas.Box(20f * units, 20f * units, 100f * units, 40f * units, new Vector4(1f, 0.5f, 0f, 1f));
        canvas.Box(20f * units, 100f * units, 100f * units, 40f * units, new Vector4(1f, 1f, 1f, 0.5f));
        canvas.Disc(new Vector2(300f, 100f) * units, 40f * units, Vector4.One);
        canvas.Text(400f * units, 200f * units, TextStyle.Large, "HP", Vector4.One);
        canvas.Gradient(400f * units, 20f * units, 200f * units, 40f * units, Vector4.One, 0f, 1f);
        canvas.Stretched(Dustline.Game.UI.Icon.PlateOn, 14f, 400f * units, 100f * units, 200f * units, 60f * units, Vector4.One);
        var frame = new RenderFrameState(new FirstPersonCamera(Vector2.Zero, 0f, 0f), []) { Overlay = canvas.Quads };
        CapturedFrameData picture = renderer.RenderAndCapture(frame);

        (byte R, byte G, byte B) At(int x, int y)
        {
            int i = ((y * width) + x) * 4;
            return (picture.RgbaPixels[i], picture.RgbaPixels[i + 1], picture.RgbaPixels[i + 2]);
        }

        (byte r, byte g, byte b) = At(70, 40);
        TestRunner.AssertTrue(r > 250 && Math.Abs(g - 128) < 4 && b < 4, $"The orange box shows as {r}, {g}, {b}.");
        TestRunner.AssertTrue(At(70, 80).R < 4 && At(140, 40).R < 4, "A box ends where it should.");
        TestRunner.AssertTrue(Math.Abs(At(70, 120).R - 128) < 4, $"Half covering white over black shows as {At(70, 120).R}.");
        TestRunner.AssertTrue(At(300, 100).R > 250 && At(270, 70).R < 4, "A disc is round.");
        TestRunner.AssertTrue(At(410, 40).R < 30 && Math.Abs(At(500, 40).R - 128) < 6 && At(590, 40).R > 225, "A gradient runs evenly.");
        (r, g, b) = At(500, 130);
        TestRunner.AssertTrue(r > 240 && g is > 140 and < 200 && b < 60 && At(598, 158).R < 40 && At(403, 103).R > 240, $"A lit plate is amber with its lower right corner cut, not {r}, {g}, {b}.");
        int bright = 0;
        for (int y = 200; y < 235; y++)
        {
            for (int x = 400; x < 440; x++)
            {
                bright += At(x, y).R > 200 ? 1 : 0;
            }
        }

        TestRunner.AssertTrue(bright is > 60 and < 700, $"The letters HP should cover part of their place, not {bright} of 1400 pixels.");
    }
}
