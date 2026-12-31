using Dustline.Engine.Graphics.DirectX12;
using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Scene;
using Dustline.Game.Combat;
using Dustline.Game.Configuration;
using Dustline.Game.Diagnostics;
using Dustline.Game.Platform;
using Dustline.Game.Rendering;
using Dustline.Game.UI;
using Dustline.Game.World;

namespace Dustline.Game;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Contains("--check", StringComparer.Ordinal))
        {
            // A failed check has to end with an error code, not with a box that waits for somebody to click it.
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        }


        string baseDirectory = AppContext.BaseDirectory;
        string configDirectory = Path.Combine(baseDirectory, "Config");
        string shaderPath = Path.Combine(baseDirectory, "Shaders", "Geometry", "SolidGeometry.hlsl");

        bool forceSoftware = args.Contains("--software", StringComparer.OrdinalIgnoreCase);
        bool isCheck = args.Contains("--check", StringComparer.Ordinal);
        bool requestDebugLayer = args.Contains("--dx12-debug", StringComparer.OrdinalIgnoreCase);

        GameConfiguration configuration = GameConfiguration.LoadFromDirectory(configDirectory);
        LevelData outpostLevel = OutpostAssets.LoadLevel();
        OutpostCharacters characters = OutpostCharacters.Load(OutpostAssets.Root);
        var targets = new ShotTargets(characters.Soldiers);
        PlayerCombat combat = PlayerCombat.LoadRack(OutpostAssets.Root, characters.Models, targets);
        SetPieces pieces = SetPieces.Load(OutpostAssets.Root, outpostLevel, characters.Models);
        RaidCast cast = RaidCast.Load(OutpostAssets.Root, outpostLevel, characters, pieces);
        var session = new OutpostSession(
            outpostLevel,
            playerSettings: Characters.Player.PlayerMovementSettings.Default with
            {
                CrouchSpeed = configuration.Input.CrouchSpeed,
                SlideSeconds = configuration.Input.SlideSeconds
            },
            horizontalFocalScale: configuration.Graphics.HorizontalFocalScale,
            soldiers: characters.Soldiers,
            combat: combat,
            pieces: pieces,
            cast: cast);

        int liveArgument = Array.IndexOf(args, "--live");
        LiveRefresh? live = liveArgument >= 0 && liveArgument + 1 < args.Length ? new LiveRefresh(args[liveArgument + 1]) : null;
        if (live is not null)
        {
            session.StartRaid(Difficulty.Normal);
            live.ReturnToPlace(session);
        }


        bool isFullscreen = configuration.Graphics.Fullscreen && !isCheck && live is null && !args.Contains("--window", StringComparer.OrdinalIgnoreCase);
        UiSheet? sheet = null;
        GameUi? ui = null;
        // A check neither reads nor touches the player's own choices.
        PlayerSettings settings = isCheck ? new PlayerSettings() : PlayerSettings.Load(PlayerSettings.DefaultPath);
        if (!forceSoftware)
        {
            int height = isFullscreen ? Screen.PrimaryScreen!.Bounds.Height : configuration.Graphics.WindowHeight;
            float scale = Canvas.ScaleFor(height);
            sheet = UiSheet.Draw(OutpostAssets.Root, scale, Silhouettes.DrawAll(characters, combat, scale));
            ui = new GameUi(session, sheet, settings, isCheck ? null : PlayerSettings.DefaultPath) { HasMotion = GameWindow.ShowsAnimations };
            if (live is not null)
            {
                ui.Play();
            }
        }

        using var audio = isCheck ? null : new Audio.GameAudio(session, configuration.Audio, settings: settings);
        using var window = new GameWindow(
            session,
            configuration,
            isFullscreen,
            (hwnd, width, height) => CreateRenderer(
                hwnd,
                width,
                height,
                shaderPath,
                outpostLevel,
                characters.Models,
                targets,
                pieces,
                sheet,
                configuration.Graphics.VerticalSync,
                forceSoftware,
                requestDebugLayer),
            live,
            ui,
            settings,
            staysOutOfTheWay: isCheck) { Audio = audio };

        if (isCheck)
        {
            window.Shown += (_, _) =>
            {
                if (!forceSoftware && window.Renderer is not DirectX12SceneRenderer)
                {
                    throw new InvalidOperationException("Hardware check fell back to software.");
                }
                StartupSelfCheck.Run(window, configDirectory);
                window.Close();
            };
        }

        Application.Run(window);
    }

    /// <summary>Hands every model on to the renderer and lets bullets meet the same triangles.</summary>
    private static IEnumerable<ModelInstances> Scenery(string root, LevelData level, ShotTargets targets, SetPieces pieces)
    {
        targets.AddScenery(pieces.Truck);
        targets.AddScenery(pieces.CameraHeads);
        foreach (ModelInstances instances in OutpostAssets.Load(root, level, pieces.HelicopterAsset))
        {
            targets.AddScenery(instances);
            // The helicopter flies away at the end, so it is drawn with what moves.
            if (instances.Model != pieces.HelicopterAsset)
            {
                yield return instances;
            }
        }
    }

    private static (IRenderer Renderer, Action<Graphics>? PresentToSurface) CreateRenderer(
        nint windowHandle,
        int width,
        int height,
        string shaderPath,
        LevelData level,
        IReadOnlyList<LoadedModelAsset> movingModels,
        ShotTargets targets,
        SetPieces pieces,
        UiSheet? sheet,
        bool verticalSync,
        bool forceSoftware,
        bool requestDebugLayer)
    {
        if (!forceSoftware)
        {
            DirectX12SceneRenderer? dx12Renderer = null;
            try
            {
                dx12Renderer = new DirectX12SceneRenderer(
                    windowHandle,
                    width,
                    height,
                    shaderPath,
                    verticalSync,
                    requestDebugLayer);

                string root = OutpostAssets.Root;
                dx12Renderer.LoadScene(Path.Combine(AppContext.BaseDirectory, "Shaders", "Materials", "TexturedEnvironment.hlsl"),
                    root, Scenery(root, level, targets, pieces), level.Environment, movingModels);
                foreach (LoadedModelAsset model in movingModels)
                {
                    model.ReleaseTextures();
                }

                pieces.HelicopterAsset.ReleaseTextures();

                // Loading leaves over a gigabyte behind. Hand it back now, or it stays until a collection halts a fight.
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

                if (sheet is not null)
                {
                    dx12Renderer.LoadOverlay(Path.Combine(AppContext.BaseDirectory, "Shaders", "Overlay", "Overlay.hlsl"), sheet.Picture);
                }

                return (dx12Renderer, null);
            }
            catch (Exception exception)
            {
                if (dx12Renderer is not null)
                {
                    dx12Renderer.Dispose();
                    throw;
                }
                Console.Error.WriteLine(
                    $"DirectX 12 initialization failed ({exception.Message}). Falling back to software geometry preview.");
            }
        }

        // The software preview draws no props, so bullets only meet the buildings and the ground.
        foreach (ModelInstances instances in level.StaticGeometry)
        {
            targets.AddScenery(instances);
        }

        var softwareRenderer = new SoftwarePreviewRenderer();
        return (softwareRenderer, softwareRenderer.PresentTo);
    }
}
