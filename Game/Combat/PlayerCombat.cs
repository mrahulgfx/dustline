using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Resources.Models;
using Dustline.Game.Audio;
using Dustline.Game.Characters.Player;
using Dustline.Game.Weapons;

namespace Dustline.Game.Combat;

/// <summary>Joins the player's gun, what they see of it, what its shots meet and the effects they leave.</summary>
public sealed class PlayerCombat
{
    // Vertical field of view the gun's place in the picture was calibrated for.
    private const float GunViewDegrees = 67f;
    private const float WidescreenAspect = 16f / 9f;
    private const float RangeMeters = 150f;
    private const float MarkSeconds = 0.14f;
    // The gun needs this much room between the eye and a wall.
    private const float RoomMeters = 0.75f;
    private const float StepBobMeters = 0.015f;
    // Where brass leaves the gun and how, seen from the eye.
    private static readonly Vector3 EjectionPort = new(0.0654f, 0.13f, 0.09f);
    private static readonly Vector3 EjectionVelocity = new(1.65f, 1.7f, 0.4f);

    // Falling, the eye ends up this high and this far on its side.
    private const float FallenEyeMeters = 0.32f;
    private const float FallenRollRadians = 0.75f;
    private const float FallSeconds = 0.75f;

    private readonly FirstPersonWeapon _view;
    private readonly ShellCasings _casings;
    private bool _sliding;

    public PlayerCombat(PlayerWeapon weapon, FirstPersonWeapon view, ShellCasings casings, ShotTargets targets)
    {
        Weapon = weapon;
        Weapon.Sounds = Sounds;
        _view = view;
        _casings = casings;
        Targets = targets;
        Models = [.. view.Models, .. casings.Models];
    }

    public PlayerWeapon Weapon { get; private set; }

    /// <summary>Seconds since the player went down, or 0 while they stand.</summary>
    public float DownSeconds { get; set; }

    /// <summary>How dark the picture is, from 0 to 1.</summary>
    public float Darkness { get; set; }

    /// <summary>The shot of the last step: where from, which way and how far. Null if none was fired.</summary>
    public (Vector3 Origin, Vector3 Direction, float Distance)? LastShot { get; private set; }

    public FirstPersonWeapon View => _view;

    public ShotTargets Targets { get; }

    public SoundCues Sounds { get; } = new();

    public CombatEffects Effects { get; } = new();

    /// <summary>The gun, the arms and the brass.</summary>
    public IReadOnlyList<DynamicModel> Models { get; }

    /// <summary>What the last shot met, for checks and later the sound of it.</summary>
    public ShotTargets.Hit? LastHit { get; private set; }

    /// <summary>What the mark over the crosshair tells about a hit.</summary>
    public enum HitMark
    {
        Body,
        Head,
        Kill
    }

    /// <summary>The last hit on somebody, and how long its mark still shows.</summary>
    public (HitMark Mark, float SecondsLeft) LastMark { get; private set; }

    public int ShotsFired { get; private set; }

    public int ShotsHit { get; private set; }

    /// <summary>Whom the player has shot.</summary>
    public int Kills { get; private set; }

    /// <summary>Draws the crosshair into the scene. Off when the HUD has its own.</summary>
    public bool ShowsCrosshair { get; set; } = true;

    /// <summary>Vertical field of view for drawing the gun, in radians.</summary>
    public float GunFieldOfViewRadians => float.DegreesToRadians(GunViewDegrees - (Weapon.Aim * Weapon.Definition.AimZoomDegrees));

    /// <summary>Loads a gun's data and models.</summary>
    /// <param name="assetsRoot">The assets directory.</param>
    /// <param name="weaponId">File name of the definition without extension.</param>
    /// <param name="models">The renderer's list of moving models, to which the parts are added.</param>
    /// <param name="targets">What its shots can meet.</param>
    public static PlayerCombat Load(string assetsRoot, string weaponId, List<LoadedModelAsset> models, ShotTargets targets)
    {
        var definition = WeaponDefinition.Load(Path.Combine(assetsRoot, "Data", "Weapons", weaponId + ".json"));
        LoadedModelAsset model = GlbModelLoader.LoadFromFile(
            Path.Combine(assetsRoot, "Models", "Weapons", definition.ModelId + ".glb"), definition.ModelId);
        var view = new FirstPersonWeapon(model, definition, models.Count);
        models.AddRange(FirstPersonWeapon.SplitModel(model));
        var casings = new ShellCasings(models.Count);
        models.Add(ShellCasings.CreateModel());
        return new PlayerCombat(new PlayerWeapon(definition), view, casings, targets);
    }

    /// <summary>A full gun and nothing left of the last fight.</summary>
    public void Reset()
    {
        Weapon = new PlayerWeapon(Weapon.Definition) { Sounds = Sounds };
        _sliding = false;
        Effects.Clear();
        Sounds.Reset();
        LastHit = null;
        LastMark = default;
        ShotsFired = ShotsHit = Kills = 0;
        DownSeconds = 0f;
    }

    /// <summary>Advances the gun by one step after the player has moved, and fires it.</summary>
    public void Update(in MovementInputState input, float deltaSeconds, PlayerController player, CollisionWorld world, float focalScale,
        PlayerHealth? health = null)
    {
        LastShot = null;
        LastMark = LastMark with { SecondsLeft = MathF.Max(0f, LastMark.SecondsLeft - deltaSeconds) };
        Effects.Update(deltaSeconds);
        _casings.Update(deltaSeconds, world, Sounds);

        Weapon.CounterClimb(-input.PitchDeltaRadians);
        Vector3 eye = Eye(player, world);
        bool isBlocked = Targets.Trace(eye, Vector3.Transform(-Vector3.UnitZ, Facing(player)), RoomMeters) is not null;
        float pace = player.IsSliding ? 0f : player.Speed / player.Settings.MovementSpeedMetersPerSecond;
        bool ready = input.Aim || input.Fire || input.FirePressed || input.ReloadPressed || Weapon.IsReloading;
        float carry = ready ? 0f : player.IsSliding ? 0.65f : player.Sprint;
        float bob = Weapon.Bob;
        bool fires = Weapon.Update(input, deltaSeconds, isBlocked, pace, carry);

        if (player.IsSliding && !_sliding)
        {
            Sounds.Play("slide", 0.6f);
        }

        _sliding = player.IsSliding;
        if (!_sliding && (int)(Weapon.Bob / MathF.PI) != (int)(bob / MathF.PI))
        {
            Sounds.Play(Sounds.Take(Sounds.Indoors(eye) ? Takes.Step : Takes.StepSand),
                0.22f + (player.Sprint * 0.14f), 0.9f + (player.Sprint * 0.1f));
        }

        // The shot goes where the sights stood, and only then does the recoil move them.
        Quaternion facing = Facing(player);
        if (fires)
        {
            Sounds.Play(Sounds.Take(Takes.Rifle), 0.55f, 0.96f + (Sounds.Roll() * 0.08f));
            Fire(eye, facing, world, focalScale);
        }

        player.Turn(Weapon.ViewKick.X, Weapon.ViewKick.Y);
        FirstPersonCamera camera = CreateCamera(player, world, focalScale);
        Matrix4x4 eyeToWorld = SlippingGun() * Matrix4x4.CreateFromQuaternion(Orientation(camera.YawRadians, camera.PitchRadians)
                * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, camera.RollRadians))
            * Matrix4x4.CreateTranslation(camera.WorldPosition);
        _view.Update(Weapon, deltaSeconds, eyeToWorld);
        float hip = 1f - WeaponMath.Ramp(Weapon.Aim, 0.2f, 0.7f);
        Effects.Build(camera, Weapon.Spread, hip * (Weapon.IsReloading || DownSeconds > 0f || !ShowsCrosshair ? 0f : 1f), health, Darkness);
    }

    /// <summary>What the player sees: the steps, the jolt of a shot, and the narrower view behind the sights.</summary>
    public FirstPersonCamera CreateCamera(PlayerController player, CollisionWorld world, float focalScale)
    {
        Vector3 eye = Eye(player, world);
        float half = float.DegreesToRadians(GunViewDegrees) / 2f;
        float zoom = MathF.Tan(half) / MathF.Tan(GunFieldOfViewRadians / 2f);
        // Faster towards the ground, as things fall.
        float down = WeaponMath.Ramp(DownSeconds, 0f, FallSeconds);
        down *= down;
        return new FirstPersonCamera(
            new Vector2(eye.X, eye.Z),
            float.Lerp(eye.Y, world.GroundHeight(player.Position) + FallenEyeMeters, down),
            player.YawRadians - Weapon.Drift.X,
            focalScale * zoom,
            pitchRadians: player.PitchRadians + Weapon.Drift.Y + (Weapon.Definition.CameraKick * Weapon.Shake * Weapon.Shake))
        {
            RollRadians = FallenRollRadians * down
        };
    }

    /// <summary>The gun slips from the hands ahead of the body and tips over.</summary>
    private Matrix4x4 SlippingGun()
    {
        float slip = WeaponMath.Ramp(DownSeconds, 0.05f, 0.6f);
        return Matrix4x4.CreateRotationZ(0.8f * slip) * Matrix4x4.CreateRotationY(0.25f * slip) * Matrix4x4.CreateRotationX(-0.55f * slip)
            * Matrix4x4.CreateTranslation(new Vector3(0.06f, -0.5f * slip, -0.04f) * slip);
    }

    private void Fire(Vector3 eye, Quaternion facing, CollisionWorld world, float focalScale)
    {
        // The gun is drawn with a wider lens than the world. Pulling a point in by the ratio of both puts what leaves
        // the barrel where the barrel is seen.
        float narrower = 1f / (2f * WidescreenAspect * focalScale * MathF.Tan(float.DegreesToRadians(GunViewDegrees) / 2f));
        Vector3 InWorld(Vector3 fromEye) => eye + Vector3.Transform(fromEye * new Vector3(narrower, narrower, 1f), facing);

        Vector3 direction = Vector3.Transform(Weapon.NextShotDirection(), facing);
        Vector3 muzzle = InWorld(_view.MuzzleFromEye);
        LastHit = Targets.Trace(eye, direction, RangeMeters);
        LastShot = (eye, direction, LastHit?.Distance ?? RangeMeters);
        ShotsFired++;
        Effects.MuzzleFlash(muzzle, direction);
        Effects.Tracer(muzzle, LastHit?.Point ?? eye + (direction * RangeMeters));
        Vector3 port = _view.GunFromEye.Apply(EjectionPort) * WeaponDefinition.MetersPerUnit;
        _casings.Eject(InWorld(port), Vector3.Transform(EjectionVelocity, facing), Sounds.Generation);

        if (LastHit is not ShotTargets.Hit hit)
        {
            return;
        }

        Sounds.Impact(hit);
        if (hit.Soldier is null)
        {
            Effects.Impact(hit.Point, hit.Normal, hit.Surface);
            return;
        }

        bool isFatal = hit.Soldier.TakeHit(hit.IsHead ? Weapon.Definition.HeadDamage : Weapon.Definition.Damage, hit.IsHead, eye, world);
        ShotsHit++;
        Kills += isFatal ? 1 : 0;
        LastMark = (hit.IsHead ? HitMark.Head : isFatal ? HitMark.Kill : HitMark.Body, MarkSeconds);
        Effects.Blood(hit.Point - (direction * 0.05f));
    }

    private Vector3 Eye(PlayerController player, CollisionWorld world) => new(
        player.Position.X,
        world.GroundHeight(player.Position) + player.EyeHeightMeters + (MathF.Sin(Weapon.Bob) * Weapon.Motion * StepBobMeters),
        player.Position.Y);

    private Quaternion Facing(PlayerController player) =>
        Orientation(player.YawRadians - Weapon.Drift.X, player.PitchRadians + Weapon.Drift.Y);

    /// <summary>The turn from the space of the eye, which looks along -Z, to the world. Yaw is positive to the right.</summary>
    private static Quaternion Orientation(float yaw, float pitch) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);
}
