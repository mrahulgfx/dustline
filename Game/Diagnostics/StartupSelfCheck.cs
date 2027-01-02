using System.Numerics;
using Dustline.Engine.Core;
using Dustline.Engine.Graphics.DirectX12;
using Dustline.Engine.Graphics.DirectX12.Resources;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Engine.Scene;
using Dustline.Game.Configuration;
using Dustline.Game.Platform;
using Dustline.Game.World;

namespace Dustline.Game.Diagnostics;

/// <summary>
/// End-to-end runtime verification invoked via <c>Dustline.dll --check</c>.
/// Confirms configuration validation, Outpost 07 geometry and spawn clearance, active renderer
/// (DirectX 12 or software fallback) rendering/resize/minimize, wall collision, and input response.
/// </summary>
public static class StartupSelfCheck
{
    // The level file has 216. The fuel truck and the table with the manifest come from raid.json, and so do cameras and the computer.
    private const int ExpectedOutpostBoxCount = 216 + 10;

    public static void Run(GameWindow window, string configDirectory)
    {
        ArgumentNullException.ThrowIfNull(window);

        // Verify shipped configuration files exist and pass validation.
        _ = GameConfiguration.LoadStrictFromDirectory(configDirectory);

        OutpostSession session = window.Session;
        if ((session.Level.Name == RaidPlan.Missions[0] && session.CollisionWorld.Boxes.Count != ExpectedOutpostBoxCount)
            || session.CollisionWorld.IsBlocked(
                session.Player.Position,
                session.Player.Settings.CollisionRadiusMeters,
                session.Player.Settings.StandingHeightMeters))
        {
            throw new InvalidDataException("Outpost geometry count or player spawn validation failed.");
        }

        if (window.Renderer is DirectX12SceneRenderer dx12Renderer)
        {
            VerifyDirectX12Renderer(window, dx12Renderer, session);
        }
        else
        {
            // Verify the WinForms software fallback renders a complete frame without throwing.
            using var offscreenBitmap = new Bitmap(window.Width, window.Height);
            window.DrawToBitmap(offscreenBitmap, new Rectangle(Point.Empty, window.Size));
        }

        VerifyWallCollisionAndInput();
    }

    private static void VerifyDirectX12Renderer(
        GameWindow window,
        DirectX12SceneRenderer renderer,
        OutpostSession session)
    {
        int width = window.ClientSize.Width;
        int height = window.ClientSize.Height;

        // Exercise minimize (0x0), restore, and alternate viewport resize before rendering.
        renderer.Resize(0, 0);
        renderer.Render(session.BuildRenderFrame());
        renderer.Resize(Math.Max(320, width / 2), Math.Max(240, height / 2));
        renderer.Render(session.BuildRenderFrame());
        renderer.Resize(width, height);

        CapturedFrameData captured = renderer.RenderAndCapture(session.BuildRenderFrame());
        if (captured.Width != width || captured.Height != height || captured.RgbaPixels.Length != width * height * 4)
        {
            throw new InvalidOperationException("DirectX 12 captured frame dimensions do not match viewport.");
        }

        // Confirm the frame contains real varied geometry pixels rather than a single flat clear color.
        bool foundVariation = false;
        byte r0 = captured.RgbaPixels[0];
        byte g0 = captured.RgbaPixels[1];
        byte b0 = captured.RgbaPixels[2];
        for (int i = 4; i < captured.RgbaPixels.Length; i += 64)
        {
            if (Math.Abs(captured.RgbaPixels[i] - r0) > 8
                || Math.Abs(captured.RgbaPixels[i + 1] - g0) > 8
                || Math.Abs(captured.RgbaPixels[i + 2] - b0) > 8)
            {
                foundVariation = true;
                break;
            }
        }

        if (!foundVariation)
        {
            throw new InvalidOperationException("DirectX 12 rendered frame appears blank or uniform.");
        }

        if (renderer.Metrics.Latest.DrawCallCount < 2 || renderer.Metrics.Latest.TriangleCount < 100_000)
        {
            throw new InvalidOperationException("DirectX 12 telemetry did not record expected Outpost 07 geometry draw call.");
        }
    }

    private static void VerifyWallCollisionAndInput()
    {
        var wallLevel = new LevelData(
            "self-check-wall",
            [new AxisAlignedBox(new Vector3(-2f, 0f, 23f), new Vector3(2f, 3f, 24f))]);

        var testSession = new OutpostSession(wallLevel);
        float stepSeconds = (float)FixedTimestepLoop.DefaultStepSeconds;

        for (int step = 0; step < 60; step++)
        {
            testSession.StepSimulation(new MovementInputState(Vector2.UnitY, 0f), stepSeconds);
        }

        if (testSession.Player.Position.Y is < 24.29f or > 24.38f)
        {
            throw new InvalidOperationException(
                $"Wall collision check failed: expected player Z in [24.29, 24.38], got {testSession.Player.Position.Y}.");
        }

        testSession.StepSimulation(new MovementInputState(Vector2.UnitX, 0.1f), stepSeconds);
        if (testSession.Player.Position.X <= 0f || testSession.Player.Forward.X <= 0f)
        {
            throw new InvalidOperationException("Input strafe or yaw turn check failed.");
        }
    }
}
