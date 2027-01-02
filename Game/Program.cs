using Dustline.Engine.Resources.Textures;
using Dustline.Engine.Graphics.DirectX12;
using Dustline.Engine.Rendering;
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

        // Beside the game, so that a copied folder brings them along.
        PackedTextureStore.Folder = Path.Combine(baseDirectory, "Cache");
        GameConfiguration configuration = GameConfiguration.LoadFromDirectory(configDirectory);
        int missionArgument = Array.IndexOf(args, "--mission");
        string first = missionArgument >= 0 && missionArgument + 1 < args.Length ? args[missionArgument + 1] : RaidPlan.Missions[0];
        int liveArgument = Array.IndexOf(args, "--live");
        bool isFullscreen = configuration.Graphics.Fullscreen && !isCheck && liveArgument < 0 && !args.Contains("--window", StringComparer.OrdinalIgnoreCase);
        // A check has it too, beside the screen.
        using Splash? splash = (isFullscreen || isCheck) && !forceSoftware
            ? new Splash(isCheck ? new Rectangle(-32000, 0, 640, 360) : Screen.PrimaryScreen!.Bounds, GameWindow.ShowsAnimations) : null;
        splash?.Reach(0f, 0.6f);
        LoadedMission mission = LoadedMission.Load(first, configuration, hasScenery: !forceSoftware);
        OutpostSession session = mission.Session;

        LiveRefresh? live = liveArgument >= 0 && liveArgument + 1 < args.Length ? new LiveRefresh(args[liveArgument + 1]) : null;
        if (live is not null)
        {
            session.StartRaid(Difficulty.Normal);
            live.ReturnToPlace(session);
        }


        splash?.Reach(0.6f, 0.75f);
        UiSheet? sheet = null;
        GameUi? ui = null;
        // A check neither reads nor touches the player's own choices.
        PlayerSettings settings = isCheck ? new PlayerSettings() : PlayerSettings.Load(PlayerSettings.DefaultPath);
        if (!forceSoftware)
        {
            int height = isFullscreen ? Screen.PrimaryScreen!.Bounds.Height : configuration.Graphics.WindowHeight;
            float scale = Canvas.ScaleFor(height);
            sheet = UiSheet.Draw(OutpostAssets.Root, scale, Silhouettes.DrawAll(mission.Characters, mission.Combat, scale));
            ui = new GameUi(session, sheet, settings, isCheck ? null : PlayerSettings.DefaultPath) { HasMotion = GameWindow.ShowsAnimations };
            if (live is not null)
            {
                ui.Play();
            }
        }

        splash?.Reach(0.75f, 0.97f);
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
                mission,
                sheet,
                configuration.Graphics.VerticalSync,
                forceSoftware,
                requestDebugLayer),
            live,
            ui,
            settings,
            staysOutOfTheWay: isCheck)
        {
            Audio = audio,
            ReadMission = id => LoadedMission.Load(id, configuration, hasScenery: true)
        };

        if (splash is not null)
        {
            splash.StayOnTop();
            window.Shown += (_, _) => window.BeginInvoke(splash.Finish);
        }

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

    private static (IRenderer Renderer, Action<Graphics>? PresentToSurface) CreateRenderer(
        nint windowHandle,
        int width,
        int height,
        string shaderPath,
        LoadedMission mission,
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

                mission.Prepare(dx12Renderer);
                dx12Renderer.ShowPreparedScene();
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

        var softwareRenderer = new SoftwarePreviewRenderer();
        return (softwareRenderer, softwareRenderer.PresentTo);
    }
}
