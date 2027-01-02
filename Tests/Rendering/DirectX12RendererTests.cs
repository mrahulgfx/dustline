using System.Numerics;
using Dustline.Engine.Graphics.Abstractions;
using Dustline.Engine.Graphics.DirectX12;
using Dustline.Engine.Graphics.DirectX12.Resources;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Resources.Textures;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Rendering.Geometry;
using Dustline.Engine.Resources;
using Dustline.Engine.Scene;
using Dustline.Engine.Input;
using Dustline.Game.Combat;
using Dustline.Game.World;
using Dustline.Tests.Engine;
using Vortice.Mathematics;

namespace Dustline.Tests.Rendering;

internal static class DirectX12RendererTests
{
    public static void Register(TestRunner runner)
    {
        runner.Run("DirectX12: initializes hardware GPU and verifies clear, depth test, and Outpost 07", HardwareMilestonesAndDepth);
        runner.Run("DirectX12: handles resize, minimize, restore, repeated launches, and disposal", ResizeMinimizeAndLifecycle);
        runner.Run("DirectX12: edges are drawn smooth", SmoothEdges);
        runner.Run("DirectX12: off-axis caster shadows the floor under a vertical camera", SunShadow);
        runner.Run("DirectX12: nothing keeps a model's pictures once they are on the card", PicturesAreReleased);
        runner.Run("DirectX12: textured Outpost, hardware instancing and scene replacement", TexturedOutpost);
        runner.Run("DirectX12: steady-state Outpost 07 rendering allocates zero managed bytes", SteadyStateZeroAllocations);
    }

    private static string ShaderPath =>
        Path.Combine(AppContext.BaseDirectory, "Shaders", "Geometry", "SolidGeometry.hlsl");

    private static LevelData LoadOutpost() =>
        OutpostAssets.LoadLevel();

    private static void HardwareMilestonesAndDepth()
    {
        using var host = CreateHostForm(640, 360);
        using var renderer = new DirectX12SceneRenderer(host.Handle, 640, 360, ShaderPath, verticalSync: false);

        TestRunner.AssertTrue(
            renderer.Capabilities.Backend == RendererBackendKind.DirectX12,
            "Expected DirectX 12 backend capability.");
        TestRunner.AssertTrue(
            !string.IsNullOrWhiteSpace(renderer.Capabilities.AdapterName),
            "Selected adapter name must not be empty.");

        var emptyBoxes = Array.Empty<Dustline.Engine.Physics.AxisAlignedBox>();

        // Milestone A: clear screen color check
        renderer.LoadMesh(null);
        renderer.ClearColor = new Color4(0.20f, 0.40f, 0.60f, 1.0f);
        var neutralFrame = new RenderFrameState(new FirstPersonCamera(Vector2.Zero, 0f, 0f), emptyBoxes);
        CapturedFrameData clearCapture = renderer.RenderAndCapture(neutralFrame);
        int centerOffset = ((clearCapture.Height / 2) * clearCapture.Width + (clearCapture.Width / 2)) * 4;
        TestRunner.AssertTrue(
            Math.Abs(clearCapture.RgbaPixels[centerOffset + 0] - 51) <= 3
            && Math.Abs(clearCapture.RgbaPixels[centerOffset + 1] - 102) <= 3
            && Math.Abs(clearCapture.RgbaPixels[centerOffset + 2] - 153) <= 3,
            "Clear screen pixel color did not match ClearColor.");

        // Milestone E: depth test verification — closer orange box (submitted first) must occlude farther blue box.
        renderer.ClearColor = new Color4(0.05f, 0.05f, 0.08f, 1.0f);
        renderer.LoadMesh(MeshBuilder.CreateDepthTestScene());
        var depthCamera = new FirstPersonCamera(new Vector2(0.0f, 0.5f), 1.2f, 0f);
        CapturedFrameData depthCapture = renderer.RenderAndCapture(new RenderFrameState(depthCamera, emptyBoxes));
        byte r = depthCapture.RgbaPixels[centerOffset + 0];
        byte b = depthCapture.RgbaPixels[centerOffset + 2];
        TestRunner.AssertTrue(
            r > b + 30,
            $"Depth test failed: expected closer orange box (R > B) at screen center, got RGB=({r},{depthCapture.RgbaPixels[centerOffset + 1]},{b}).");

        // Milestone G: Outpost 07 geometry draw call & triangle telemetry
        LevelData outpost = LoadOutpost();
        var session = new OutpostSession(outpost);
        renderer.LoadMesh(MeshBuilder.CreateOutpostBoxesMesh(outpost.CollisionBoxes));
        _ = renderer.RenderAndCapture(session.BuildRenderFrame());

        TestRunner.AssertTrue(renderer.Metrics.Latest.DrawCallCount == 1, "Expected 1 batched Outpost 07 draw call.");
        TestRunner.AssertTrue(renderer.Metrics.Latest.TriangleCount == 2 + (12 * outpost.CollisionBoxes.Count), $"Unexpected number of Outpost 07 triangles, got {renderer.Metrics.Latest.TriangleCount}.");
    }

    private static void SmoothEdges()
    {
        using var host = CreateHostForm(320, 180);
        using var renderer = new DirectX12SceneRenderer(host.Handle, 320, 180, ShaderPath, verticalSync: false) { ClearColor = new Color4(0f, 0f, 0f, 1f) };
        renderer.LoadMesh(MeshBuilder.CreateDepthTestScene());
        // Tilted, so that the sides of the box cross the pixels.
        var camera = new FirstPersonCamera(new Vector2(0f, 0.5f), 1.2f, 0f) { RollRadians = 0.12f };
        CapturedFrameData picture = renderer.RenderAndCapture(new RenderFrameState(camera, []));
        int Brightness(int x, int y)
        {
            int at = ((y * picture.Width) + x) * 4;
            return picture.RgbaPixels[at] + picture.RgbaPixels[at + 1] + picture.RgbaPixels[at + 2];
        }

        int edges = 0;
        int smooth = 0;
        for (int y = 0; y < picture.Height; y++)
        {
            for (int x = 0; x + 2 < picture.Width; x++)
            {
                (int outside, int edge, int inside) = (Brightness(x, y), Brightness(x + 1, y), Brightness(x + 2, y));
                if (outside == 0 && inside > 60)
                {
                    edges++;
                    smooth += edge > inside / 8 && edge < inside * 7 / 8 ? 1 : 0;
                }
            }
        }

        TestRunner.AssertTrue(edges > 20 && smooth > edges / 4, $"Only {smooth} of {edges} edge pixels lie between both sides.");
    }

    private static void ResizeMinimizeAndLifecycle()
    {
        LevelData outpost = LoadOutpost();
        var session = new OutpostSession(outpost);

        for (int cycle = 0; cycle < 2; cycle++)
        {
            using var host = CreateHostForm(480, 270);
            var renderer = new DirectX12SceneRenderer(host.Handle, 480, 270, ShaderPath, verticalSync: false);
            IRenderer iface = renderer;

            renderer.LoadMesh(MeshBuilder.CreateUnitCube(Vector4.One));
            iface.Render(session.BuildRenderFrame());

            // Minimize (0x0) must skip safely without throwing, then restore cleanly.
            iface.Resize(0, 0);
            iface.Render(session.BuildRenderFrame());
            iface.Resize(640, 360);
            CapturedFrameData restored = renderer.RenderAndCapture(session.BuildRenderFrame());
            TestRunner.AssertTrue(restored.Width == 640 && restored.Height == 360, "Restored capture dimensions mismatch.");

            iface.Dispose();
            iface.Dispose(); // Idempotent dispose.

            TestRunner.AssertThrows<ObjectDisposedException>(() => iface.Resize(320, 180), "DX12 Resize after Dispose");
            TestRunner.AssertThrows<ObjectDisposedException>(() => iface.Render(session.BuildRenderFrame()), "DX12 Render after Dispose");
        }
    }

    private static void SteadyStateZeroAllocations()
    {
        LevelData outpost = LoadOutpost();
        var session = new OutpostSession(outpost);

        using var host = CreateHostForm(640, 360);
        using var renderer = new DirectX12SceneRenderer(host.Handle, 640, 360, ShaderPath, verticalSync: false);
        renderer.LoadMesh(MeshBuilder.CreateOutpostBoxesMesh(outpost.CollisionBoxes));

        for (int warmup = 0; warmup < 8; warmup++)
        {
            renderer.Render(session.BuildRenderFrame());
        }

        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 30; i++)
        {
            renderer.Render(session.BuildRenderFrame());
        }
        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;

        TestRunner.AssertTrue(
            allocatedBytes == 0,
            $"Expected 0 managed bytes allocated during steady-state DX12 rendering, got {allocatedBytes} bytes over 30 frames.");
    }

    private static void SunShadow()
    {
        // The upper plate lies on the sun ray but outside the camera ray to the centre pixel.
        TexturedVertex Corner(float x, float z) => new(new Vector3(x, 0, z), Vector3.UnitY,
            new Vector4(1, 0, 0, -1), Vector2.Zero, Vector4.One);
        var floor = new ModelPrimitivePart("floor",
            [Corner(-1, -1), Corner(-1, 1), Corner(1, 1), Corner(1, -1)], [0, 1, 2, 0, 2, 3],
            SurfaceMaterialDefinition.CreateDefault(), new AxisAlignedBox(new(-1, 0, -1), new(1, 0, 1)));
        var model = new LoadedModelAsset("plate", [new ModelLodLevel(0, [floor])], floor.LocalBounds,
            new Dictionary<string, DecodedTextureData>());
        using var host = CreateHostForm(320, 180);
        using var renderer = new DirectX12SceneRenderer(host.Handle, 320, 180, ShaderPath, verticalSync: false);
        string shader = Path.Combine(AppContext.BaseDirectory, "Shaders", "Materials", "TexturedEnvironment.hlsl");
        var caster = Matrix4x4.CreateScale(0.55f) * Matrix4x4.CreateTranslation(SceneFrameConstants.DefaultSunDirection * 3);
        renderer.LoadScene(shader, OutpostAssets.Root, [new ModelInstances(model, [Matrix4x4.CreateScale(5), caster])]);
        var camera = new FirstPersonCamera(Vector2.Zero, 6f, 0f, pitchRadians: -1.55f);
        var pixels = renderer.RenderAndCapture(new RenderFrameState(camera, [])).RgbaPixels;
        // The same scene once more, prepared by another thread while this one goes on drawing.
        Task beside = Task.Run(() => renderer.PrepareScene(shader, OutpostAssets.Root, [new ModelInstances(model, [Matrix4x4.CreateScale(5), caster])]));
        while (!beside.IsCompleted)
        {
            renderer.Render(new RenderFrameState(camera, []));
        }

        beside.GetAwaiter().GetResult();
        renderer.ShowPreparedScene();
        TestRunner.AssertTrue(renderer.RenderAndCapture(new RenderFrameState(camera, [])).RgbaPixels.SequenceEqual(pixels), "A scene prepared beside another looks the same.");
        int shadow = pixels[4 * (90 * 320 + 160)];
        int lit = pixels[4 * (90 * 320 + 100)];
        TestRunner.AssertTrue(shadow > 10 && shadow + 20 < lit, $"Expected indirect light in shadow. Shadow={shadow}, lit={lit}.");
    }

    private static void PicturesAreReleased()
    {
        using var host = CreateHostForm(320, 180);
        using var renderer = new DirectX12SceneRenderer(host.Handle, 320, 180, ShaderPath, verticalSync: false);
        (WeakReference picture, LoadedModelAsset[] parts) = LoadSplitModel(renderer);
        GC.Collect();
        TestRunner.AssertTrue(!picture.IsAlive, "A picture stays in memory after its upload.");
        GC.KeepAlive(parts);
    }

    // Two parts of one model share its pictures, as the arms and the body of a gun do.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (WeakReference Picture, LoadedModelAsset[] Parts) LoadSplitModel(DirectX12SceneRenderer renderer)
    {
        TexturedVertex Corner(float x, float z) => new(new Vector3(x, 0, z), Vector3.UnitY, new Vector4(1, 0, 0, -1), Vector2.Zero, Vector4.One);
        var picture = new DecodedTextureData("cloth", 4, 4, TextureColorSpace.Srgb, [new TextureMipLevel(4, 4, new byte[64])]);
        var pictures = new Dictionary<string, DecodedTextureData> { ["cloth"] = picture };
        ModelPrimitivePart Triangle(string? key) => new("part", [Corner(-1, -1), Corner(-1, 1), Corner(1, 1)], [0, 1, 2],
            SurfaceMaterialDefinition.CreateDefault() with { BaseColorTextureKey = key }, new AxisAlignedBox(new(-1, 0, -1), new(1, 0, 1)));
        ModelPrimitivePart mesh = Triangle("cloth");
        LoadedModelAsset[] parts = [.. new[] { "arms", "body" }.Select(name =>
            new LoadedModelAsset(name, [new ModelLodLevel(0, [mesh])], mesh.LocalBounds, pictures))];
        var ground = new LoadedModelAsset("ground", [new ModelLodLevel(0, [Triangle(null)])],
            mesh.LocalBounds, new Dictionary<string, DecodedTextureData>());
        renderer.LoadScene(Path.Combine(AppContext.BaseDirectory, "Shaders", "Materials", "TexturedEnvironment.hlsl"),
            OutpostAssets.Root, [new ModelInstances(ground, [Matrix4x4.Identity])], movingModels: parts);
        foreach (LoadedModelAsset part in parts)
        {
            part.ReleaseTextures();
        }

        return (new WeakReference(picture), parts);
    }

    private static void TexturedOutpost()
    {
        var characters = SoldierTests.Characters.Value;
        LevelData outpost = LoadOutpost();
        var targets = new ShotTargets([]);
        targets.AddScenery(outpost.StaticGeometry[0]);
        List<LoadedModelAsset> models = [.. characters.Models];
        PlayerCombat combat = PlayerCombat.Load(OutpostAssets.Root, "m4a1", models, targets);
        var session = new OutpostSession(outpost, soldiers: characters.Soldiers, combat: combat);
        using var host = CreateHostForm(640, 360);
        using var renderer = new DirectX12SceneRenderer(host.Handle, 640, 360, ShaderPath, verticalSync: false);
        string root = OutpostAssets.Root;
        string shader = Path.Combine(AppContext.BaseDirectory, "Shaders", "Materials", "TexturedEnvironment.hlsl");
        renderer.LoadScene(shader, root, OutpostAssets.Load(root, session.Level), session.Level.Environment, models);
        var frame = session.BuildRenderFrame();
        var capture = renderer.RenderAndCapture(frame);
        var stats = renderer.Metrics.Latest;
        TestRunner.AssertTrue(stats.TriangleCount > 100_000 && stats.DrawCallCount is > 1 and < 899,
            $"Unexpected textured scene workload: {stats}");
        TestRunner.AssertTrue(capture.RgbaPixels.Where((_, i) => i % 4 == 0).Distinct().Count() > 80,
            "Expected varied shading across the visible environment.");

        // The soldiers have to change the picture both where they stand and where their shadow falls.
        var empty = renderer.RenderAndCapture(frame with { DynamicModels = null, Sprites = default });
        int changed = capture.RgbaPixels.Zip(empty.RgbaPixels).Count(pair => Math.Abs(pair.First - pair.Second) > 24);
        TestRunner.AssertTrue(changed > 400 && renderer.Metrics.Latest.TriangleCount < stats.TriangleCount - 10_000,
            $"Skinned models are missing from the frame: {changed} colour values differ.");

        // The gun fills the lower middle of the picture.
        int CountGunPixels(RenderFrameState seen)
        {
            byte[] with = renderer.RenderAndCapture(seen).RgbaPixels;
            byte[] without = renderer.RenderAndCapture(seen with { DynamicModels = [.. seen.DynamicModels!.Where(model => !model.IsViewModel)] }).RgbaPixels;
            return with.Zip(without).Count(pair => Math.Abs(pair.First - pair.Second) > 24);
        }

        TestRunner.AssertTrue(CountGunPixels(frame) > 20_000, "The gun is missing from the picture.");
        session.StepSimulation(new MovementInputState(Vector2.Zero, 0f) { Fire = true, FirePressed = true }, 1f / 60f);
        RenderFrameState firing = session.BuildRenderFrame();
        TestRunner.AssertTrue(firing.Sprites.Count > 3, "A shot must leave a flash.");
        byte[] flash = renderer.RenderAndCapture(firing).RgbaPixels;
        byte[] dark = renderer.RenderAndCapture(firing with { Sprites = default }).RgbaPixels;
        TestRunner.AssertTrue(flash.Zip(dark).Count(pair => pair.First > pair.Second + 40) > 300, "The muzzle flash adds no light.");

        for (int i = 0; i < 12; i++)
        {
            renderer.Render(firing);
        }
        TestRunner.AssertTrue(renderer.Metrics.Latest.ManagedBytesAllocated == 0, "Textured frame allocated memory.");
        renderer.LoadMesh(null);
        renderer.Render(frame);
        TestRunner.AssertTrue(renderer.Metrics.Latest.DrawCallCount == 0, "Old scene remained bound.");
    }

    private static Form CreateHostForm(int width, int height)
    {
        var form = new Form
        {
            ClientSize = new System.Drawing.Size(width, height),
            FormBorderStyle = FormBorderStyle.FixedSingle,
            ShowInTaskbar = false
        };
        form.CreateControl();
        return form;
    }
}
