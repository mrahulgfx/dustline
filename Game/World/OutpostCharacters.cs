using Dustline.Engine.Animation;
using Dustline.Engine.Resources.Models;
using Dustline.Game.Characters.Soldiers;

namespace Dustline.Game.World;

/// <summary>The soldiers of Outpost 07 and the models the renderer needs for them.</summary>
public sealed record OutpostCharacters(List<LoadedModelAsset> Models, IReadOnlyList<Soldier> Soldiers)
{
    /// <summary>A body without a rifle that is not in the level: the HUD draws the player's stance from it.</summary>
    public required Soldier Figure { get; init; }

    public static OutpostCharacters Load(string assetsRoot)
    {
        var placement = SoldierPlacement.Load(Path.Combine(assetsRoot, "Maps", "Outpost07", "characters.json"));
        var clips = MovementClips.Load(Path.Combine(assetsRoot, "Animations", "soldier_moves.bin"));
        var grip = WeaponGrip.Load(Path.Combine(assetsRoot, "Data", "Weapons", "m4a1-grip.json"));

        List<LoadedModelAsset> models = LoadRifle(assetsRoot);
        Skeleton rifle = models[0].Skeleton!;
        var soldiers = new List<Soldier>();
        foreach (var entry in placement.Soldiers)
        {
            int body = models.FindIndex(model => model.AssetPath == entry.ModelId);
            if (body < 0)
            {
                body = models.Count;
                models.Add(GlbModelLoader.LoadFromFile(
                    Path.Combine(assetsRoot, "Models", "Characters", entry.ModelId + ".glb"), entry.ModelId));
            }

            Skeleton skeleton = models[body].Skeleton!;
            var rig = new SoldierRig(skeleton, rifle, grip, clips, startSeconds: soldiers.Count * 3.7f, unarmed: entry.Unarmed);
            soldiers.Add(new Soldier(rig, skeleton, body, rifleModel: 0, entry));
        }

        // The first soldier's body, relaxed and with empty hands.
        SoldierPlacement.Entry first = placement.Soldiers[0];
        int figure = models.FindIndex(model => model.AssetPath == first.ModelId);
        Skeleton bones = models[figure].Skeleton!;
        return new OutpostCharacters(models, soldiers)
        {
            Figure = new Soldier(new SoldierRig(bones, rifle, grip, clips, unarmed: true), bones, figure, rifleModel: 0,
                new SoldierPlacement.Entry(first.ModelId, [0f, 0f], 0f, Unarmed: true))
        };
    }

    /// <summary>The soldiers' rifle: its body and, because it leaves the rifle in a reload, the magazine as a model of its own.</summary>
    public static List<LoadedModelAsset> LoadRifle(string assetsRoot)
    {
        LoadedModelAsset whole = GlbModelLoader.LoadFromFile(Path.Combine(assetsRoot, "Models", "Weapons", "rifle.glb"), "rifle");
        LoadedModelAsset Take(string part) => new($"rifle_{part}",
            [.. whole.LodLevels.Select(level => new ModelLodLevel(level.LodIndex, [.. level.Parts.Where(mesh => mesh.Name.Contains(part, StringComparison.Ordinal))]))],
            whole.LocalBounds, whole.EmbeddedTextures) { Skeleton = whole.Skeleton };
        return [Take("body"), Take("magazine")];
    }
}
