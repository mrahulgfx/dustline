using System.Numerics;
using Dustline.Engine.Graphics.DirectX12;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Resources.Textures;
using Dustline.Engine.Scene;
using Dustline.Game.Characters.Soldiers;
using Dustline.Game.Combat;
using Dustline.Game.Weapons;
using Dustline.Game.World;

namespace Dustline.Editor;

/// <summary>Everything read from the project's files, on an empty floor: the models, the renderer and both benches.</summary>
public sealed class Studio : IDisposable
{
    private const float FloorMeters = 40f;
    private readonly DirectX12SceneRenderer _renderer;
    private readonly EffectSprite[] _sprites = new EffectSprite[512];

    /// <param name="assets">The project's Assets folder.</param>
    /// <param name="surface">Handle of the control to draw in.</param>
    /// <param name="width">Its width in pixels.</param>
    /// <param name="height">Its height in pixels.</param>
    /// <param name="gunId">Name of the gun's file without extension.</param>
    public Studio(string assets, nint surface, int width, int height, string gunId)
    {
        string weapons = Path.Combine(assets, "Data", "Weapons");
        Gun = new HoldFile<WeaponDefinition>(Path.Combine(weapons, gunId + ".json"), WeaponDefinition.Load, static gun =>
        [
            new Hold("right hand", "rightFingers", gun.RightFingers, "rightOffset", gun.RightOffset),
            new Hold("left hand", "leftFingers", gun.LeftFingers, "leftOffset", gun.LeftOffset),
            new Hold("left on magazine", "magazineFingers", gun.MagazineFingers, "magazineOffset", gun.MagazineOffset)
        ]);
        // Every soldier carries the M4A1 so far.
        Grip = new HoldFile<WeaponGrip>(Path.Combine(weapons, "m4a1-grip.json"), WeaponGrip.Load, static grip =>
        [
            new Hold("right hand", "right", grip.Right, "rightOffset", grip.RightOffset),
            new Hold("left hand", "left", grip.Left, "leftOffset", grip.LeftOffset),
            new Hold("left on magazine", "magazine", grip.Magazine, "magazineOffset", grip.MagazineOffset)
        ]);

        List<LoadedModelAsset> models = OutpostCharacters.LoadRifle(assets);
        string[] people = [.. Directory.GetFiles(Path.Combine(assets, "Models", "Characters"), "*.glb").Order(StringComparer.Ordinal)];
        People = [.. people.Select(path => Path.GetFileNameWithoutExtension(path).Replace("characters_", "", StringComparison.Ordinal))];
        models.AddRange(people.Select(path => GlbModelLoader.LoadFromFile(path, Path.GetFileNameWithoutExtension(path))));
        var clips = MovementClips.Load(Path.Combine(assets, "Animations", "soldier_moves.bin"));
        Characters = new PersonBench([.. people.Select((_, i) => (i + 2, models[i + 2].Skeleton!))], models[0].Skeleton!, clips,
            () => ShowsSaved ? Grip.Saved : Grip.Edited);

        LoadedModelAsset gunModel = GlbModelLoader.LoadFromFile(Path.Combine(assets, "Models", "Weapons", Gun.Saved.ModelId + ".glb"), Gun.Saved.ModelId);
        int firstGunModel = models.Count;
        models.AddRange(FirstPersonWeapon.SplitModel(gunModel));
        var casings = new ShellCasings(models.Count);
        models.Add(ShellCasings.CreateModel());
        Hands = new HandBench(gunModel, firstGunModel, casings, () => ShowsSaved ? Gun.Saved : Gun.Edited);

        string shaders = Path.Combine(AppContext.BaseDirectory, "Shaders");
        _renderer = new DirectX12SceneRenderer(surface, width, height, Path.Combine(shaders, "Geometry", "SolidGeometry.hlsl"), verticalSync: true);
        _renderer.LoadScene(Path.Combine(shaders, "Materials", "TexturedEnvironment.hlsl"), assets, [new ModelInstances(CreateFloor(), [Matrix4x4.Identity])],
            new LevelEnvironment(), models);
        models.ForEach(model => model.ReleaseTextures());
    }

    /// <summary>The player's hands on the gun.</summary>
    public HoldFile<WeaponDefinition> Gun { get; }

    /// <summary>The characters' hands on their rifle.</summary>
    public HoldFile<WeaponGrip> Grip { get; }

    public HandBench Hands { get; }

    public PersonBench Characters { get; }

    public IReadOnlyList<string> People { get; }

    /// <summary>Shows the hands as the files have them, to compare.</summary>
    public bool ShowsSaved { get; set; }

    public DirectX12SceneRenderer Renderer => _renderer;

    public RenderFrameState Compose(Bench bench, bool showsBones, float aspect)
    {
        RenderFrameState frame = bench.Frames(aspect);
        if (!showsBones)
        {
            return frame;
        }

        int count = frame.Sprites.Count;
        frame.Sprites.AsSpan().CopyTo(_sprites);
        foreach (bool isLeft in (ReadOnlySpan<bool>)[true, false])
        {
            var (shoulder, elbow, wrist) = bench.Arm(isLeft);
            _sprites[count++] = Line(shoulder, elbow, frame.Camera.WorldPosition);
            _sprites[count++] = Line(elbow, wrist, frame.Camera.WorldPosition);
        }

        return frame with { Sprites = new ArraySegment<EffectSprite>(_sprites, 0, count) };
    }

    public void Dispose() => _renderer.Dispose();

    /// <summary>A thin bar that is drawn over everything, or the arm would hide its own bones.</summary>
    private static EffectSprite Line(Vector3 from, Vector3 to, Vector3 eye)
    {
        Vector3 along = (to - from) / 2f;
        Vector3 middle = from + along;
        Vector3 across = Vector3.Cross(along, eye - middle);
        across = across.LengthSquared() > 1e-10f ? Vector3.Normalize(across) : Vector3.UnitX;
        return new EffectSprite(middle, 0f, across * (0.0025f * Vector3.Distance(eye, middle)), EffectKind.Crosshair, along, 0f, new Vector4(1f, 0.34f, 0.01f, 1f));
    }

    private static LoadedModelAsset CreateFloor()
    {
        TexturedVertex Corner(float x, float z) => new(new Vector3(x, 0f, z) * FloorMeters, Vector3.UnitY, new Vector4(1f, 0f, 0f, 1f), Vector2.Zero, Vector4.One);
        var grey = new SurfaceMaterialDefinition { Name = "editor_floor", BaseColorFactor = new Vector4(0.3f, 0.3f, 0.3f, 1f), MetallicFactor = 0f, RoughnessFactor = 0.9f, DoubleSided = true };
        var bounds = new AxisAlignedBox(new Vector3(-FloorMeters, -0.01f, -FloorMeters), new Vector3(FloorMeters, 0.01f, FloorMeters));
        var part = new ModelPrimitivePart("floor", [Corner(-1f, -1f), Corner(1f, -1f), Corner(1f, 1f), Corner(-1f, 1f)], [0, 2, 1, 0, 3, 2], grey, bounds);
        return new LoadedModelAsset("editor_floor", [new ModelLodLevel(0, [part])], bounds, new Dictionary<string, DecodedTextureData>());
    }
}
