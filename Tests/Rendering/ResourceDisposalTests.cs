using System.Numerics;
using Dustline.Engine.Core;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Resources;
using Dustline.Engine.Scene;
using Dustline.Game.Configuration;
using Dustline.Game.Platform;
using Dustline.Game.Rendering;
using Dustline.Game.World;

namespace Dustline.Tests.Rendering;

internal static class ResourceDisposalTests
{
    public static void Register(TestRunner runner)
    {
        runner.Run("Renderer: IRenderer lifecycle handles resize, minimize, present, and disposal", RendererLifecycleAndDisposal);
        runner.Run("Renderer: steady-state Outpost 07 rendering allocates zero managed bytes", SteadyStateRenderZeroAllocations);
        runner.Run("Simulation: cached fixed-step tick allocates zero managed bytes", SteadyStateTickZeroAllocations);
    }

    private static void RendererLifecycleAndDisposal()
    {
        var frame = new RenderFrameState(
            new FirstPersonCamera(new Vector2(0f, 10f), 1.65f, 0f),
            [new AxisAlignedBox(new Vector3(-2f, 0f, -2f), new Vector3(2f, 5f, 2f))]);

        var softwareRenderer = new SoftwarePreviewRenderer();
        IRenderer renderer = softwareRenderer;

        // Minimized / zero-sized viewport must be ignored safely without throwing.
        renderer.Resize(0, 0);
        renderer.Render(frame);

        // Resize, render, and present via IRenderer + PresentTo.
        renderer.Resize(320, 180);
        renderer.Render(frame);

        // Resize larger to verify backbuffer and backdrop brush reallocation.
        renderer.Resize(640, 360);
        renderer.Render(frame);

        using (var targetSurface = new Bitmap(640, 360))
        using (var targetGraphics = Graphics.FromImage(targetSurface))
        {
            softwareRenderer.PresentTo(targetGraphics);
            Color centerPixel = targetSurface.GetPixel(320, 180);
            TestRunner.AssertTrue(centerPixel.A == 255, "Presented surface must contain opaque pixels.");
        }

        // Direct offscreen rendering path must also work cleanly.
        using (var directSurface = new Bitmap(320, 180))
        using (var directGraphics = Graphics.FromImage(directSurface))
        {
            softwareRenderer.RenderTo(directGraphics, frame, directSurface.Width, directSurface.Height);
            TestRunner.AssertTrue(directSurface.GetPixel(160, 90).A == 255, "Direct rendered surface must be opaque.");
        }

        renderer.Dispose();
        renderer.Dispose(); // Idempotent disposal must not throw.

        TestRunner.AssertThrows<ObjectDisposedException>(() => renderer.Resize(100, 100), "Resize after Dispose");
        TestRunner.AssertThrows<ObjectDisposedException>(() => renderer.Render(frame), "Render after Dispose");

        using var afterDisposeSurface = new Bitmap(100, 100);
        using var afterDisposeGraphics = Graphics.FromImage(afterDisposeSurface);
        TestRunner.AssertThrows<ObjectDisposedException>(
            () => softwareRenderer.PresentTo(afterDisposeGraphics),
            "PresentTo after Dispose");
        TestRunner.AssertThrows<ObjectDisposedException>(
            () => softwareRenderer.RenderTo(afterDisposeGraphics, frame, 100, 100),
            "RenderTo after Dispose");
    }

    private static void SteadyStateRenderZeroAllocations()
    {
        LevelData level = OutpostAssets.LoadLevel();
        var session = new OutpostSession(level);

        using var softwareRenderer = new SoftwarePreviewRenderer();
        IRenderer renderer = softwareRenderer;
        renderer.Resize(1152, 648);

        using var presentSurface = new Bitmap(1152, 648);
        using var presentGraphics = Graphics.FromImage(presentSurface);

        // Warm up JIT, face list capacity, and cached GDI+ surfaces.
        for (int warmup = 0; warmup < 5; warmup++)
        {
            RenderFrameState warmupFrame = session.BuildRenderFrame();
            renderer.Render(warmupFrame);
            softwareRenderer.PresentTo(presentGraphics);
        }

        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (int iteration = 0; iteration < 30; iteration++)
        {
            RenderFrameState currentFrame = session.BuildRenderFrame();
            renderer.Render(currentFrame);
            softwareRenderer.PresentTo(presentGraphics);
        }
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

        TestRunner.AssertTrue(
            allocatedBytes == 0,
            $"Expected 0 managed bytes allocated during steady-state rendering, got {allocatedBytes} bytes over 30 frames.");
    }

    private static void SteadyStateTickZeroAllocations()
    {
        LevelData level = OutpostAssets.LoadLevel();
        var session = new OutpostSession(level);
        var inputCollector = new WinFormsInputCollector(new InputConfig());
        var timestepLoop = new FixedTimestepLoop();

        Action<float> cachedStepCallback = stepDeltaSeconds =>
        {
            MovementInputState input = inputCollector.ConsumeStepInput();
            session.StepSimulation(input, stepDeltaSeconds);
        };

        inputCollector.OnKeyDown(Keys.W);
        for (int warmup = 0; warmup < 5; warmup++)
        {
            timestepLoop.Advance(FixedTimestepLoop.DefaultStepSeconds, cachedStepCallback);
        }

        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (int tick = 0; tick < 120; tick++)
        {
            timestepLoop.Advance(FixedTimestepLoop.DefaultStepSeconds, cachedStepCallback);
        }
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

        TestRunner.AssertTrue(
            allocatedBytes == 0,
            $"Expected 0 managed bytes allocated during steady-state simulation ticks, got {allocatedBytes} bytes over 120 ticks.");
    }
}
