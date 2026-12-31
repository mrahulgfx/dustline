using Dustline.Engine.Animation;
using Dustline.Engine.Resources.Models;
using Dustline.Game.Characters.Soldiers;
using Dustline.Game.Weapons;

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
        foreach (string id in placement.Soldiers.Select(entry => entry.ModelId).Distinct(StringComparer.Ordinal))
        {
            models.Add(GlbModelLoader.LoadFromFile(Path.Combine(assetsRoot, "Models", "Characters", id + ".glb"), id));
        }

        var gun = WeaponDefinition.Load(Path.Combine(assetsRoot, "Data", "Weapons", "ak.json"));
        int guardRifle = models.Count;
        AddGuardRifle(assetsRoot, gun.ModelId, models);
        var guardGrip = new WeaponGrip
        {
            Left = gun.LeftFingers, Right = gun.RightFingers, Magazine = gun.MagazineFingers,
            Open = gun.OpenFingers, Relaxed = gun.RelaxedFingers,
            LeftOffset = gun.LeftOffset, RightOffset = gun.RightOffset, MagazineOffset = gun.MagazineOffset
        };
        var soldiers = new List<Soldier>();
        foreach (var entry in placement.Soldiers)
        {
            int body = models.FindIndex(model => model.AssetPath == entry.ModelId);
            int weapon = entry.Hostile ? guardRifle : 0;
            Skeleton skeleton = models[body].Skeleton!;
            var rig = new SoldierRig(skeleton, models[weapon].Skeleton!, entry.Hostile ? guardGrip : grip, clips,
                startSeconds: soldiers.Count * 3.7f, unarmed: entry.Unarmed);
            soldiers.Add(new Soldier(rig, skeleton, body, weapon, entry));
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

    private static void AddGuardRifle(string root, string id, List<LoadedModelAsset> models)
    {
        var gun = GlbModelLoader.LoadFromFile(Path.Combine(root, "Models", "Weapons", id + ".glb"), id);
        // Keep the weapon sockets but leave the first-person arms and their skin out of the guard model.
        var sockets = gun.Skeleton! with { Joints = [], InverseBinds = [] };
        var parts = FirstPersonWeapon.SplitModel(gun);
        void Add(string name, IReadOnlyList<ModelPrimitivePart> meshes) =>
            models.Add(new LoadedModelAsset(id + name, [new ModelLodLevel(0, meshes)], gun.LocalBounds, gun.EmbeddedTextures)
            {
                Skeleton = sockets
            });
        Add("_body", [.. parts[1].LodLevels[0].Parts, .. parts[2].LodLevels[0].Parts]);
        Add("_magazine", parts[3].LodLevels[0].Parts);
    }

    /// <summary>Loads the friendly soldier's rifle and its detachable magazine.</summary>
    public static List<LoadedModelAsset> LoadRifle(string assetsRoot)
    {
        LoadedModelAsset whole = GlbModelLoader.LoadFromFile(Path.Combine(assetsRoot, "Models", "Weapons", "rifle.glb"), "rifle");
        LoadedModelAsset Take(string part) => new($"rifle_{part}",
            [.. whole.LodLevels.Select(level => new ModelLodLevel(level.LodIndex, [.. level.Parts.Where(mesh => mesh.Name.Contains(part, StringComparison.Ordinal))]))],
            whole.LocalBounds, whole.EmbeddedTextures) { Skeleton = whole.Skeleton };
        return [Take("body"), Take("magazine")];
    }
}
