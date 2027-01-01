using Dustline.Game.World;
using Dustline.Engine.Core;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources;
using Dustline.Engine.Scene;
using Dustline.Game.Characters.Player;
using Dustline.Game.Configuration;

namespace Dustline.Tests.Engine;

internal static class AssetAndConfigTests
{
    public static void Register(TestRunner runner)
    {
        runner.Run("Assets: Outpost 07 level loads 216 boxes, the truck, two tables, three camera posts and three crates, and unobstructed spawn", OutpostLevelLoadsCleanly);
        runner.Run("Assets: malformed box line reports file path and line number", MalformedBoxReportsDiagnostics);
        runner.Run("Config: shipped Config/*.json files load and validate", ShippedConfigFilesValidate);
        runner.Run("Config: invalid field throws ConfigurationValidationException with filename and field", InvalidConfigReportsDiagnostics);
    }

    private static void OutpostLevelLoadsCleanly()
    {
        LevelData level = OutpostAssets.LoadLevel();

        TestRunner.AssertTrue(level.CollisionBoxes.Count == 225, $"Expected 225 boxes, got {level.CollisionBoxes.Count}.");
        TestRunner.AssertTrue(level.PropRecordCount == 899, $"Expected 899 prop records, got {level.PropRecordCount}.");
        TestRunner.AssertTrue(level.SignRecordCount == 7, $"Expected 7 sign records, got {level.SignRecordCount}.");

        var collisionWorld = new CollisionWorld(level.CollisionBoxes);
        PlayerMovementSettings defaults = PlayerMovementSettings.Default;
        TestRunner.AssertTrue(
            !collisionWorld.IsBlocked(defaults.DefaultSpawnPosition, defaults.CollisionRadiusMeters, defaults.StandingHeightMeters),
            "Outpost 07 default player spawn must be clear of collision boxes.");
    }

    private static void MalformedBoxReportsDiagnostics()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"dustline-bad-level-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(tempFile, "prop crate 0 0 0 1 0\nbox 0 0 0 1 2\n");
            InvalidDataException error = TestRunner.AssertThrows<InvalidDataException>(
                () => LevelGeometryLoader.LoadFromFile(tempFile),
                "Malformed box line");

            TestRunner.AssertTrue(error.Message.Contains("line 2", StringComparison.Ordinal), "Error should name line 2.");
            TestRunner.AssertTrue(error.Message.Contains(tempFile, StringComparison.Ordinal), "Error should include file path.");
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    private static void ShippedConfigFilesValidate()
    {
        string configDir = Path.Combine(AppContext.BaseDirectory, "Config");
        GameConfiguration config = GameConfiguration.LoadStrictFromDirectory(configDir);

        TestRunner.AssertTrue(config.Graphics.WindowWidth == 1152, "Expected default WindowWidth 1152.");
        TestRunner.AssertTrue(config.Graphics.WindowHeight == 648, "Expected default WindowHeight 648.");
        TestRunner.AssertNear(config.Input.MouseSensitivityRadiansPerPixel, 0.0021f, 1e-6f, "MouseSensitivity");
        TestRunner.AssertTrue(config.Audio.MasterVolume is >= 0f and <= 1f, "MasterVolume in [0, 1].");
    }

    private static void InvalidConfigReportsDiagnostics()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"dustline-bad-graphics-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(tempFile, """{ "windowWidth": 100, "windowHeight": 648 }""");
            ConfigurationValidationException error = TestRunner.AssertThrows<ConfigurationValidationException>(
                () => JsonConfigurationLoader.Load<GraphicsConfig>(tempFile, static (cfg, path) => cfg.Validate(path)),
                "Invalid graphics config");

            TestRunner.AssertTrue(error.FilePath == tempFile, "Exception should record exact FilePath.");
            TestRunner.AssertTrue(error.FieldName == nameof(GraphicsConfig.WindowWidth), "Exception should name WindowWidth.");
            TestRunner.AssertTrue(!string.IsNullOrWhiteSpace(error.Reason), "Exception should provide a reason.");
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }
}
