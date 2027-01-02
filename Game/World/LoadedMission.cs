using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Resources.Textures;
using Dustline.Engine.Scene;
using Dustline.Game.Characters.Player;
using Dustline.Game.Combat;
using Dustline.Game.Configuration;

namespace Dustline.Game.World;

/// <summary>Everything of one mission, read from its files and ready for a renderer.</summary>
public sealed record LoadedMission(LevelData Level, OutpostCharacters Characters, ShotTargets Targets, PlayerCombat Combat, SetPieces Pieces, OutpostSession Session)
{
    /// <summary>What stands still, for the renderer. Bullets have met it already.</summary>
    private readonly List<ModelInstances> _scenery = [];

    /// <summary>Reads a mission. Takes some seconds and may run beside the game.</summary>
    /// <param name="mission">The name of its folder.</param>
    /// <param name="configuration">Speeds and view.</param>
    /// <param name="hasScenery">Whether anybody will draw its props.</param>
    public static LoadedMission Load(string mission, GameConfiguration configuration, bool hasScenery)
    {
        string root = OutpostAssets.Root;
        LevelData level = OutpostAssets.LoadLevel(root, mission);
        OutpostCharacters characters = OutpostCharacters.Load(root, mission);
        var targets = new ShotTargets(characters.Soldiers);
        PlayerCombat combat = PlayerCombat.LoadRack(root, characters.Models, targets);
        SetPieces pieces = SetPieces.Load(root, level, characters.Models, combat);
        // The training has no headquarters, and so nobody there.
        RaidCast? cast = RaidPlan.Load(root, mission).Headquarters is null ? null : RaidCast.Load(root, level, characters, pieces);
        float[] start = RaidPlan.Load(root, mission).Start;
        var session = new OutpostSession(
            level,
            playerSettings: PlayerMovementSettings.Default with { CrouchSpeed = configuration.Input.CrouchSpeed, SlideSeconds = configuration.Input.SlideSeconds },
            horizontalFocalScale: configuration.Graphics.HorizontalFocalScale,
            spawnPosition: new(start[0], start[1]),
            soldiers: characters.Soldiers,
            combat: combat,
            pieces: pieces,
            cast: cast,
            spawnYawRadians: float.DegreesToRadians(start[2]));
        var loaded = new LoadedMission(level, characters, targets, combat, pieces, session);
        if (hasScenery)
        {
            targets.AddScenery(pieces.Truck);
            targets.AddScenery(pieces.CameraHeads);
            foreach (ModelInstances instances in OutpostAssets.Load(root, level, pieces.HelicopterAsset))
            {
                targets.AddScenery(instances);
                // The helicopter flies away at the end, so it is drawn with what moves.
                if (instances.Model != pieces.HelicopterAsset)
                {
                    loaded._scenery.Add(instances);
                }
            }

            var packed = new Dictionary<DecodedTextureData, DecodedTextureData>();
            foreach (LoadedModelAsset model in characters.Models.Concat(loaded._scenery.Select(instances => instances.Model)))
            {
                model.PackTextures(packed);
            }
        }
        else
        {
            // The software preview draws no props, so bullets only meet the buildings and the ground.
            foreach (ModelInstances instances in level.StaticGeometry)
            {
                targets.AddScenery(instances);
            }
        }

        return loaded;
    }

    /// <summary>Hands it to the renderer beside what it shows now, and lets go of the pictures. May run beside the game.</summary>
    internal void Prepare(Engine.Graphics.DirectX12.DirectX12SceneRenderer renderer)
    {
        renderer.PrepareScene(Path.Combine(AppContext.BaseDirectory, "Shaders", "Materials", "TexturedEnvironment.hlsl"), OutpostAssets.Root, _scenery, Level.Environment, Characters.Models);
        foreach (LoadedModelAsset model in Characters.Models)
        {
            model.ReleaseTextures();
        }

        foreach (ModelInstances instances in _scenery)
        {
            instances.Model.ReleaseTextures();
        }

        Pieces.HelicopterAsset.ReleaseTextures();
        _scenery.Clear();
        // Loading leaves over a gigabyte behind. Hand it back now, or it stays until a collection halts a fight.
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }
}
