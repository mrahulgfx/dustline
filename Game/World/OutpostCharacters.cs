using System.Numerics;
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

    /// <summary>Recorded movement, for whoever else plays a part.</summary>
    public required MovementClips Clips { get; init; }

    /// <summary>How hands close on the friendly rifle, which is the first of the models.</summary>
    public required WeaponGrip Grip { get; init; }

    public static OutpostCharacters Load(string assetsRoot, string mission = "Outpost07")
    {
        var placement = SoldierPlacement.Load(Path.Combine(assetsRoot, "Maps", mission, "characters.json"));
        var clips = MovementClips.Load(Path.Combine(assetsRoot, "Animations", "soldier_moves.bin"));
        var grip = WeaponGrip.Load(Path.Combine(assetsRoot, "Data", "Weapons", "m4a1-grip.json"));

        // Unpacking the people's large pictures takes seconds, so every model gets a core of its own.
        var gun = WeaponDefinition.Load(Path.Combine(assetsRoot, "Data", "Weapons", "ak.json"));
        string[] people = [.. placement.Soldiers.Select(entry => entry.ModelId).Distinct(StringComparer.Ordinal)];
        var bodies = new LoadedModelAsset[people.Length];
        List<LoadedModelAsset> models = [];
        List<LoadedModelAsset> guardGun = [];
        Parallel.Invoke(
            [() => models = LoadRifle(assetsRoot), () => AddGuardRifle(assetsRoot, gun.ModelId, guardGun),
                .. people.Select((id, i) => (Action)(() =>
                {
                    LoadedModelAsset body = GlbModelLoader.LoadFromFile(Path.Combine(assetsRoot, "Models", "Characters", id + ".glb"), id);
                    bodies[i] = id == "characters_arctic" ? Darker(body) : body;
                }))]);
        Skeleton rifle = models[0].Skeleton!;
        models.AddRange(bodies);
        int guardRifle = models.Count;
        models.AddRange(guardGun);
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
            Clips = clips,
            Grip = grip,
            Figure = new Soldier(new SoldierRig(bones, rifle, grip, clips, unarmed: true), bones, figure, rifleModel: 0,
                new SoldierPlacement.Entry(first.ModelId, [0f, 0f], 0f, Unarmed: true))
        };
    }

    /// <summary>White on snow in white haze cannot be made out at 20 meters, while its wearer sees the player well: so grey.</summary>
    private static LoadedModelAsset Darker(LoadedModelAsset model) => new(model.AssetPath,
        [.. model.LodLevels.Select(level => new ModelLodLevel(level.LodIndex, [.. level.Parts.Select(part => new ModelPrimitivePart(part.Name,
            [.. part.Vertices], [.. part.Indices], part.Material with { BaseColorFactor = part.Material.BaseColorFactor * new Vector4(0.34f, 0.37f, 0.43f, 1f) }, part.LocalBounds)
            { Influences = part.Influences })]))],
        model.LocalBounds, model.EmbeddedTextures) { Skeleton = model.Skeleton };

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
