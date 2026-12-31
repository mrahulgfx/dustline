using System.Numerics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Engine.Resources.Textures;
using Dustline.Engine.Scene;
using Dustline.Game.Combat;

namespace Dustline.Game.World;

/// <summary>
/// What changes in the level: the fuel truck and its wreck, the charge, the manifest, the helicopter's rotor, and the
/// drums that burst when they are shot.
/// </summary>
/// <remarks>Collision stays as it is: a wreck and a burst drum stand where they stood.</remarks>
public sealed class SetPieces
{
    public const string DrumModel = "Barrel_02";
    public const string HelicopterModel = "uh60";
    private const string RotorMaterial = "mainrotor";
    // Middle of the blades in the model's own space.
    private static readonly Vector3 RotorHub = new(-0.275f, 0f, 0f);
    private const float RotorRadiansPerSecond = 24f;
    private const float RotorClipSeconds = 5f;
    private const float TakeOffAfterSeconds = 0.8f;
    private const float TurnRadiansPerSecond = 0.55f;
    private const float DustBelowMeters = 12f;
    private const float DustHeightMeters = 0.2f;
    private const float PlumeSeconds = 0.16f;
    private const float DrumBurnsForSeconds = 14f;
    private const float DrumHeightMeters = 1.15f;
    private const float DrumReachMeters = 0.55f;
    private const float DrumFuseSeconds = 0.22f;
    // Swollen by the heat, and so a little outside the whole drum that it covers, at every level of detail.
    private static readonly Vector3 BurntShell = new(1.12f, 1.03f, 1.12f);
    private const int HitsToBurst = 2;

    private sealed class Drum(Vector3 place, DynamicModel burnt)
    {
        public readonly Vector3 Place = place;
        public readonly DynamicModel Burnt = burnt;
        public int Hits;
        public float? Fuse;
        public bool IsBurst;
        public float BurnsFor;
    }

    private readonly TruckFigure _truck;
    private readonly int _truckModel;
    private readonly DynamicModel _wreck;
    private readonly DynamicModel _charge;
    private readonly DynamicModel _manifest;
    private readonly DynamicModel _rotor;
    private readonly DynamicModel _body;
    private readonly PropPlacement _pad;
    private Matrix4x4 _helicopter;
    private float? _flight;
    private float _heading;
    private Vector3 _flown;
    private Vector3 _velocity;
    private readonly Drum[] _drums;
    private readonly SecurityCameras _cameras;
    private readonly List<DynamicModel> _shown = new(32);
    private bool _isWrecked;
    private bool _hasCharge;
    private bool _hasManifest;
    private float _rotorPart;
    private float _rotorTurn;
    private float _rotorSound;
    private float _plume;

    private SetPieces(int truckModel, Matrix4x4 parked, DynamicModel wreck, DynamicModel charge, DynamicModel manifest, DynamicModel rotor, DynamicModel body, PropPlacement pad,
        Drum[] drums, LoadedModelAsset helicopterModel, ModelInstances truckScenery, SecurityCameras cameras)
    {
        _cameras = cameras;
        (_truckModel, _wreck, _charge, _manifest, _rotor, _body, _pad, _drums) = (truckModel, wreck, charge, manifest, rotor, body, pad, drums);
        _truck = new TruckFigure(truckModel, parked);
        HelicopterAsset = helicopterModel;
        Truck = truckScenery;
        Reset();
    }

    /// <summary>The whole helicopter, for bullets.</summary>
    public LoadedModelAsset HelicopterAsset { get; }

    /// <summary>The truck where it stands, for bullets.</summary>
    public ModelInstances Truck { get; }

    /// <summary>Another truck like the one with the fuel, open at the back.</summary>
    internal TruckFigure CreateTruck() => new(_truckModel, Matrix4x4.Identity, isOpen: true);

    /// <summary>What the renderer draws now.</summary>
    public IReadOnlyList<DynamicModel> Models => _shown;

    /// <summary>The heads of the cameras as they hang at rest, for bullets.</summary>
    public required ModelInstances CameraHeads { get; init; }

    /// <summary>The cameras that watch the place.</summary>
    public SecurityCameras Cameras => _cameras;

    /// <summary>Drums that have burst, for checks.</summary>
    public int BurstDrums => _drums.Count(drum => drum.IsBurst);

    /// <summary>Loads the models and places them.</summary>
    /// <param name="assetsRoot">The assets directory.</param>
    /// <param name="level">Where helicopter and drums stand.</param>
    /// <param name="models">The renderer's list of moving models, to which these are added.</param>
    public static SetPieces Load(string assetsRoot, LevelData level, List<LoadedModelAsset> models)
    {
        RaidPlan plan = RaidPlan.Load(assetsRoot);
        LoadedModelAsset Read(string folder, string id) => GlbModelLoader.LoadFromFile(Path.Combine(assetsRoot, "Models", folder, id + ".glb"), id);
        LoadedModelAsset truck = null!, charge = null!, helicopter = null!, drum = null!, camera = null!;
        Parallel.Invoke(() => truck = Read("Vehicles", "truck"), () => charge = Read("Props", "charge"),
            () => helicopter = Read("Vehicles", HelicopterModel), () => drum = Read("Props", DrumModel), () => camera = Read("Props", "cctv"));

        var ground = OutpostAssets.IndexGround(level);
        DynamicModel Add(LoadedModelAsset model, Matrix4x4 world, float radius)
        {
            models.Add(model);
            return new DynamicModel(models.Count - 1, [world]) { RadiusMeters = radius, Centre = Vector3.Transform((model.LocalBounds.Min + model.LocalBounds.Max) / 2f, world) };
        }

        var at = new Vector2(plan.Truck[0], plan.Truck[1]);
        Matrix4x4 parked = Matrix4x4.CreateRotationY(float.DegreesToRadians(plan.TruckYawDegrees)) * Matrix4x4.CreateTranslation(at.X, ground.HeightAt(at), at.Y);
        PropPlacement pad = level.Props.First(prop => prop.ModelId == HelicopterModel);
        LoadedModelAsset burntDrum = Burnt(drum);
        models.Add(burntDrum);
        int burntIndex = models.Count - 1;
        Drum[] drums = [.. level.Props.Where(prop => prop.ModelId == DrumModel).Select(prop => new Drum(prop.Position,
            new DynamicModel(burntIndex, [Matrix4x4.CreateScale(BurntShell) * prop.CreateWorldMatrix()]) { RadiusMeters = 1.2f, Centre = prop.Position + new Vector3(0f, 0.5f, 0f) }))];

        var table = new Vector2(plan.Table[0], plan.Table[1]);
        return new SetPieces(
            TruckFigure.AddModels(truck, models),
            parked,
            Add(Burnt(truck), parked, 4.5f),
            Add(charge, Matrix4x4.Identity, 0.3f),
            Add(EnvironmentMeshBuilder.CreateManifest(), Matrix4x4.CreateTranslation(table.X + 0.2f, ground.HeightAt(table) + EnvironmentMeshBuilder.TableHeightMeters, table.Y), 0.4f),
            Add(Only(helicopter, isRotor: true), pad.CreateWorldMatrix(), 9f),
            Add(Only(helicopter, isRotor: false), pad.CreateWorldMatrix(), 10f),
            pad,
            drums,
            helicopter,
            new ModelInstances(truck, [parked]),
            SecurityCameras.Create(camera, [.. plan.Cameras.Select(post =>
                (new Vector3(post[0], ground.HeightAt(new Vector2(post[0], post[1])), post[1]), float.DegreesToRadians(post[2])))], models))
        {
            CameraHeads = new ModelInstances(SecurityCameras.HeadOf(camera), [.. plan.Cameras.Select(post => Matrix4x4.CreateRotationY(float.DegreesToRadians(post[2]))
                * Matrix4x4.CreateTranslation(post[0], ground.HeightAt(new Vector2(post[0], post[1])), post[1]))])
        };
    }

    private static LoadedModelAsset Only(LoadedModelAsset model, bool isRotor) => new(isRotor ? "uh60_rotor" : "uh60_body",
        [.. model.LodLevels.Select(level => new ModelLodLevel(level.LodIndex,
            [.. level.Parts.Where(part => part.Material.Name.Contains(RotorMaterial, StringComparison.OrdinalIgnoreCase) == isRotor)]))],
        model.LocalBounds, model.EmbeddedTextures);

    /// <summary>The same shape, burnt out.</summary>
    private static LoadedModelAsset Burnt(LoadedModelAsset model) => new(model.AssetPath + "_burnt",
        [.. model.LodLevels.Select(level => new ModelLodLevel(level.LodIndex, [.. level.Parts.Select(part => new ModelPrimitivePart(part.Name,
            [.. part.Vertices], [.. part.Indices], part.Material with
            {
                Name = part.Material.Name + "_burnt", // The paint is gone, so only the shape is left: soot over rusty metal.
                BaseColorTextureKey = null, BaseColorFactor = new Vector4(0.055f, 0.042f, 0.034f, 1f), Weathering = 0f, EmissiveFactor = Vector3.Zero, MetallicFactor = 0.1f,
                RoughnessFactor = 1f, AlphaMode = AlphaRenderMode.Opaque
            }, part.LocalBounds))]))],
        model.LocalBounds, model.EmbeddedTextures);

    /// <summary>Everything whole and in its place.</summary>
    internal void Reset()
    {
        _isWrecked = _hasCharge = false;
        _cameras.Reset();
        _hasManifest = true;
        _rotorPart = _rotorTurn = _rotorSound = _plume = _heading = 0f;
        _flight = null;
        _flown = _velocity = Vector3.Zero;
        PlaceHelicopter();
        foreach (Drum drum in _drums)
        {
            (drum.Hits, drum.Fuse, drum.IsBurst, drum.BurnsFor) = (0, null, false, 0f);
        }

        TurnRotor(0f);
        Show();
    }

    internal void SwitchCamerasOff()
    {
        _cameras.SwitchOff();
        Show();
    }

    internal void TakeManifest()
    {
        _hasManifest = false;
        Show();
    }

    internal void PlantCharge(Vector3 at)
    {
        _hasCharge = true;
        _charge.Matrices[0] = Matrix4x4.CreateTranslation(at);
        _charge.Centre = at;
        Show();
    }

    internal void WreckTruck()
    {
        _hasCharge = false;
        _isWrecked = true;
        Show();
    }

    /// <summary>How fast the rotor turns, from 0 to 1.</summary>
    internal void SpinUp(float part) => _rotorPart = Math.Clamp(part * 1.6f, 0.12f, 1f);

    /// <summary>Middle of the helicopter, wherever it is by now.</summary>
    internal Vector3 HelicopterMiddle => _pad.Position + _flown + new Vector3(0f, 1.8f, 0f);

    /// <summary>The player is aboard: up, about, nose down and away.</summary>
    internal void TakeOff()
    {
        _flight = 0f;
        _rotorPart = 1f;
    }

    private void Fly(float seconds, float deltaSeconds)
    {
        float t = MathF.Max(0f, seconds - TakeOffAfterSeconds);
        // Out over the desert, not across the roofs.
        var away = Vector2.Normalize(new Vector2(_pad.Position.X, _pad.Position.Z));
        float turn = MathF.IEEERemainder(MathF.Atan2(away.Y, -away.X) - _heading, MathF.Tau);
        _heading += Math.Clamp(turn, -TurnRadiansPerSecond * deltaSeconds, TurnRadiansPerSecond * deltaSeconds) * EnvironmentMeshBuilder.SmoothStep(t, 0.8f, 2.4f);
        (float sin, float cos) = MathF.SinCos(_heading);
        Vector3 wanted = (new Vector3(-cos, 0f, sin) * (14f * EnvironmentMeshBuilder.SmoothStep(t, 2f, 5f) * MathF.Max(0f, MathF.Cos(turn))))
            + (Vector3.UnitY * (6f * EnvironmentMeshBuilder.SmoothStep(t, 0f, 3f)));
        _velocity += (wanted - _velocity) * deltaSeconds;
        _flown += _velocity * deltaSeconds;
        PlaceHelicopter(0.16f * EnvironmentMeshBuilder.SmoothStep(t, 1.5f, 4f));
    }

    private void PlaceHelicopter(float noseDown = 0f)
    {
        _helicopter = Matrix4x4.CreateScale(_pad.UniformScale) * Matrix4x4.CreateRotationZ(noseDown) * Matrix4x4.CreateRotationY(_pad.YawRadians + _heading)
            * Matrix4x4.CreateTranslation(_pad.Position + _flown);
        _body.Matrices[0] = _helicopter;
        _body.Centre = _rotor.Centre = HelicopterMiddle;
    }

    /// <summary>A bullet met something: a drum bursts at the second hit.</summary>
    internal void OnHit(Vector3 point)
    {
        if (_cameras.OnHit(point))
        {
            Show();
        }

        if (Nearest(point) is Drum drum && ++drum.Hits >= HitsToBurst)
        {
            drum.Fuse ??= 0f;
        }
    }

    /// <summary>A blast sets off the drums it reaches, each a moment later.</summary>
    internal void OnBlast(Vector3 at, float reachMeters)
    {
        foreach (Drum drum in _drums)
        {
            float distance = Vector3.Distance(at, drum.Place);
            if (!drum.IsBurst && distance < reachMeters)
            {
                drum.Fuse ??= DrumFuseSeconds * (0.5f + (distance / reachMeters));
            }
        }
    }

    internal void Update(float deltaSeconds, OutpostSession session)
    {
        PlayerCombat combat = session.Combat!;
        if (session.Scene is null && _cameras.Update(session.Squad!, session.Player.IsCrouched, deltaSeconds))
        {
            Show();
            session.RefreshModels();
        }

        foreach (Drum drum in _drums)
        {
            if (drum.Fuse is float left && !drum.IsBurst)
            {
                drum.Fuse = left - deltaSeconds;
                if (drum.Fuse <= 0f)
                {
                    drum.IsBurst = true;
                    drum.BurnsFor = DrumBurnsForSeconds;
                    Show();
                    // From its lid, or its own box would shield everybody.
                    session.BlowUp(drum.Place + new Vector3(0f, 0.6f, 0f), OutpostSession.DrumBlast);
                    session.RefreshModels();
                }
            }

            drum.BurnsFor = MathF.Max(0f, drum.BurnsFor - deltaSeconds);
        }

        if (_flight is float seconds)
        {
            _flight = seconds + deltaSeconds;
            Fly(seconds, deltaSeconds);
        }

        if (_rotorPart > 0f)
        {
            TurnRotor(deltaSeconds);
            _rotorSound -= deltaSeconds;
            if (_rotorSound <= 0f)
            {
                _rotorSound = RotorClipSeconds;
                combat.Sounds.PlayAt("rotor", _rotor.Centre, 0.25f + (0.45f * _rotorPart), 14f);
            }
        }

        _plume -= deltaSeconds;
        if (_plume > 0f)
        {
            return;
        }

        _plume = PlumeSeconds;
        if (_isWrecked)
        {
            Burn(combat.Effects, _wreck.Centre + new Vector3((combat.Sounds.Roll() - 0.5f) * 5f, 0.6f, 0f), 1.9f);
        }

        foreach (Drum drum in _drums)
        {
            if (drum.BurnsFor > 0f)
            {
                Burn(combat.Effects, drum.Place + new Vector3(0f, DrumHeightMeters, 0f), 0.4f);
            }
        }

        if (_rotorPart > 0.5f && _flown.Y < DustBelowMeters)
        {
            // The wind of the blades drives dust out over the ground.
            (float sin, float cos) = MathF.SinCos(combat.Sounds.Roll() * MathF.Tau);
            var way = new Vector3(cos, 0f, sin);
            Vector3 pad = _pad.Position + new Vector3(_flown.X, 0f, _flown.Z);
            combat.Effects.Dust(pad + (way * 4f) + new Vector3(0f, DustHeightMeters, 0f), way * (4f * _rotorPart), 0.3f * _rotorPart);
        }
    }

    private static void Burn(CombatEffects effects, Vector3 at, float size)
    {
        effects.Plume(at, new Vector4(0.05f, 0.045f, 0.04f, 0.7f), 1.5f, 0.5f * size);
        effects.Flame(at, 0.45f * size);
    }

    private Drum? Nearest(Vector3 point)
    {
        foreach (Drum drum in _drums)
        {
            var away = new Vector2(point.X - drum.Place.X, point.Z - drum.Place.Z);
            if (!drum.IsBurst && away.Length() < DrumReachMeters && point.Y > drum.Place.Y - 0.1f && point.Y < drum.Place.Y + DrumHeightMeters + 0.1f)
            {
                return drum;
            }
        }

        return null;
    }

    private void TurnRotor(float deltaSeconds)
    {
        _rotorTurn = (_rotorTurn + (_rotorPart * RotorRadiansPerSecond * deltaSeconds)) % MathF.Tau;
        _rotor.Matrices[0] = Matrix4x4.CreateTranslation(-RotorHub) * Matrix4x4.CreateRotationY(_rotorTurn) * Matrix4x4.CreateTranslation(RotorHub) * _helicopter;
    }

    private void Show()
    {
        _shown.Clear();
        if (_isWrecked)
        {
            _shown.Add(_wreck);
        }
        else
        {
            _shown.AddRange(_truck.Models);
        }

        _shown.Add(_rotor);
        _shown.Add(_body);
        _shown.AddRange(_cameras.Models);
        if (_hasManifest)
        {
            _shown.Add(_manifest);
        }

        if (_hasCharge)
        {
            _shown.Add(_charge);
        }

        foreach (Drum drum in _drums)
        {
            if (drum.IsBurst)
            {
                _shown.Add(drum.Burnt);
            }
        }
    }
}
