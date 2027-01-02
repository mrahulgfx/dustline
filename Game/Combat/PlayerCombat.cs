using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Resources.Models;
using Dustline.Game.Audio;
using Dustline.Game.Characters.Player;
using Dustline.Game.Characters.Soldiers;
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
    // The head of a runner: lower than standing, and lowest 0.11 seconds after each footfall.
    private const float RunLowersMeters = 0.041f;
    private const float StepDipMeters = 0.025f;
    private const float DipsAfterFootfall = 1.95f;
    // How the gun goes down to be changed for another, and comes up again, per second.
    private const float LowerPerSecond = 9f;
    private const float RaisePerSecond = 4.2f;
    // Pellets lose their force on the way. A bullet does not at these distances.
    private const float PelletWeakensFromMeters = 9f;
    private const float PelletWeakestAtMeters = 32f;
    private const float PelletWeakest = 0.2f;
    private const float PelletHeadFactor = 2f;
    // Size of the player's own flash against a guard's. The flame fills a little less than half of its picture. A gun that keeps firing would hide what it is fired at.
    private const float PistolFlash = 2.6f;
    private const float SingleFlash = 2.3f;
    private const float AutomaticFlash = 2f;
    private const float QuietFlash = 0.25f;
    // Behind sights that hide the muzzle it has to show around them, behind a pistol's it must not hide the target.
    private const float AimedSingle = 0.5f;
    private const float AimedAutomatic = 0.8f;
    // How hard a hit throws the head, in radians per second, and the spring that brings it back.
    private const float JoltSpeed = 0.75f;
    private const float JoltStiffness = 190f;
    private const float JoltDamping = 17f;
    private const int JoltStepsPerSecond = 240;

    // How brass leaves the gun, seen from the eye.
    private static readonly Vector3 EjectionVelocity = new(1.65f, 1.7f, 0.4f);

    // Falling, the eye ends up this high and this far on its side.
    private const float FallenEyeMeters = 0.32f;
    private const float FallenRollRadians = 0.75f;
    private const float FallSeconds = 0.75f;

    private readonly record struct Struck(Soldier Soldier, float Damage, bool IsHead, Vector3 Point);

    private readonly PlayerWeapon[] _weapons;
    private readonly FirstPersonWeapon[] _views;
    private readonly IReadOnlyList<DynamicModel>[] _models;
    private readonly bool[] _isCarried;
    private readonly bool[] _isOwned;
    private readonly ShellCasings _casings;
    private readonly List<Struck> _struck = new(8);
    private int _slot;
    private int? _next;
    private Vector2 _jolt;
    private Vector2 _joltSpeed;
    private float _low;
    private bool _sliding;
    private bool _inAir;

    /// <summary>The player with a single gun.</summary>
    public PlayerCombat(PlayerWeapon weapon, FirstPersonWeapon view, ShellCasings casings, ShotTargets targets)
        : this([weapon], [view], [true], casings, targets)
    {
    }

    /// <summary>The player with a whole rack.</summary>
    /// <param name="weapons">Every gun there is.</param>
    /// <param name="views">What the player sees of each.</param>
    /// <param name="isCarried">Which of them they have in a mission.</param>
    /// <param name="casings">The brass.</param>
    /// <param name="targets">What shots can meet.</param>
    private PlayerCombat(PlayerWeapon[] weapons, FirstPersonWeapon[] views, bool[] isCarried, ShellCasings casings, ShotTargets targets)
    {
        _weapons = weapons;
        _views = views;
        _isCarried = isCarried;
        _isOwned = [.. isCarried];
        _casings = casings;
        _models = [.. views.Select(view => (IReadOnlyList<DynamicModel>)[.. view.Models, .. view.Silencer is null ? [] : new[] { view.Silencer }, .. casings.Models])];
        Targets = targets;
        foreach (PlayerWeapon weapon in weapons)
        {
            weapon.Sounds = Sounds;
        }
    }

    /// <summary>The gun in the player's hands.</summary>
    public PlayerWeapon Weapon => _weapons[_slot];

    /// <summary>How long the carried guns are shown after a change, in seconds.</summary>
    public const float GunsShownSeconds = 3f;

    /// <summary>How long they take to appear.</summary>
    public const float GunsAppearSeconds = 0.15f;

    /// <summary>Seconds since the player reached for another gun, or since the start.</summary>
    public float SinceChange { get; private set; }

    /// <summary>The gun in the hands, or the one they are reaching for.</summary>
    public int WantedSlot => _next ?? _slot;

    /// <summary>How many guns the rack has, carried or not.</summary>
    public int GunCount => _weapons.Length;

    /// <summary>The gun with this place in the rack.</summary>
    public PlayerWeapon GunAt(int slot) => _weapons[slot];

    /// <summary>What the player sees of it.</summary>
    public FirstPersonWeapon ViewAt(int slot) => _views[slot];

    /// <summary>Its place in the rack, from 0.</summary>
    public int Slot => _slot;

    /// <summary>Whether the gun is on its way down to be changed for another.</summary>
    public bool IsSwitching => _next is not null;

    /// <summary>Seconds since the player went down, or 0 while they stand.</summary>
    public float DownSeconds { get; set; }

    /// <summary>How dark the picture is, from 0 to 1.</summary>
    public float Darkness { get; set; }

    /// <summary>The shot of the last step: where from, which way and how far. Null if none was fired.</summary>
    public (Vector3 Origin, Vector3 Direction, float Distance)? LastShot { get; private set; }

    public FirstPersonWeapon View => _views[_slot];

    public ShotTargets Targets { get; }

    public SoundCues Sounds { get; } = new();

    public CombatEffects Effects { get; } = new();

    /// <summary>The gun, the arms and the brass. Another list as soon as another gun is in the hands.</summary>
    public IReadOnlyList<DynamicModel> Models => _models[_slot];

    /// <summary>What is left of them while the telescope is before the eye.</summary>
    public IReadOnlyList<DynamicModel> ModelsBehindScope => _casings.Models;

    /// <summary>What the last shot met, for checks and later the sound of it.</summary>
    public ShotTargets.Hit? LastHit { get; private set; }

    /// <summary>A bullet of the player met something other than a soldier.</summary>
    public event Action<Vector3>? HitScenery;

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

    /// <summary>Loads every gun of the rack.</summary>
    /// <param name="assetsRoot">The assets directory.</param>
    /// <param name="models">The renderer's list of moving models, to which the parts are added.</param>
    /// <param name="targets">What shots can meet.</param>
    public static PlayerCombat LoadRack(string assetsRoot, List<LoadedModelAsset> models, ShotTargets targets)
    {
        string folder = Path.Combine(assetsRoot, "Data", "Weapons");
        WeaponRack rack = WeaponRack.Load(Path.Combine(folder, "rack.json"));
        // Unpacking the pictures of eight guns takes long enough to share the work.
        var loaded = new (WeaponDefinition Definition, LoadedModelAsset Model)[rack.Guns.Length];
        Parallel.For(0, loaded.Length, i =>
        {
            WeaponDefinition definition = WeaponDefinition.Load(Path.Combine(folder, rack.Guns[i] + ".json"));
            loaded[i] = (definition, GlbModelLoader.LoadFromFile(
                Path.Combine(assetsRoot, "Models", "Weapons", definition.ModelId + ".glb"), definition.ModelId));
        });

        var views = new FirstPersonWeapon[loaded.Length];
        for (int i = 0; i < loaded.Length; i++)
        {
            views[i] = new FirstPersonWeapon(loaded[i].Model, loaded[i].Definition, models.Count);
            models.AddRange(FirstPersonWeapon.SplitModel(loaded[i].Model));
        }

        var casings = new ShellCasings(models.Count);
        models.Add(ShellCasings.CreateModel());
        views[0].Silencer = new DynamicModel(models.Count, new Matrix4x4[1]) { RadiusMeters = 1f, IsViewModel = true };
        models.Add(GlbModelLoader.LoadFromFile(Path.Combine(assetsRoot, "Models", "Props", "suppressor.glb"), "suppressor"));
        return new PlayerCombat([.. loaded.Select((gun, slot) => new PlayerWeapon(gun.Definition, slot: slot))], views,
            [.. rack.Guns.Select(gun => rack.Carried.Contains(gun))], casings, targets);
    }

    /// <summary>Decides which guns the player has, from the next <see cref="Reset"/> on.</summary>
    /// <param name="hasWholeRack">Everything there is, instead of what they carry into a mission.</param>
    public void Equip(bool hasWholeRack)
    {
        for (int i = 0; i < _isOwned.Length; i++)
        {
            _isOwned[i] = hasWholeRack || _isCarried[i];
        }
    }

    /// <summary>Takes a gun and perhaps the silencer, and rounds for all the player has.</summary>
    internal void Resupply(int slot, bool hasSilencer)
    {
        for (int i = 0; i < _weapons.Length; i++)
        {
            if (_isOwned[i])
            {
                _weapons[i].AddReserve(_weapons[i].Definition.ResupplyRounds);
            }
        }

        if (slot < _isOwned.Length)
        {
            _isOwned[slot] = true;
        }

        HasSilencer |= hasSilencer;
        // The strip of guns shows what has come.
        SinceChange = 0f;
    }

    /// <summary>Whether the player has found the silencer of the first gun.</summary>
    public bool HasSilencer { get; private set; }

    /// <summary>Whether the gun in hand can take the silencer.</summary>
    public bool TakesSilencer => HasSilencer && _slot == 0;

    private void ChangeSilencer()
    {
        if (TakesSilencer && !IsSwitching && !Weapon.IsReloading && _low == 0f)
        {
            _weapons[0].IsSilenced = _views[0].IsSilenced = !Weapon.IsSilenced;
            LowerForThrow();
            Sounds.Play("mag_in", 0.6f);
        }
    }

    /// <summary>A hand leaves the gun for a throw, and it comes up again from below.</summary>
    internal void LowerForThrow() => _low = 1f;

    /// <summary>Whether the player has the gun with this place in the rack.</summary>
    public bool Owns(int slot) => slot >= 0 && slot < _isOwned.Length && _isOwned[slot];

    /// <summary>Full guns and nothing left of the last fight.</summary>
    public void Reset()
    {
        for (int i = 0; i < _weapons.Length; i++)
        {
            _weapons[i] = new PlayerWeapon(_weapons[i].Definition, slot: i) { Sounds = Sounds };
            _views[i].Snap();
        }

        HasSilencer = _views[0].IsSilenced = false;
        _slot = 0;
        _next = null;
        _low = 0f;
        SinceChange = 0f;
        _sliding = _inAir = false;
        Effects.Clear();
        Sounds.Reset();
        LastHit = null;
        LastMark = default;
        ShotsFired = ShotsHit = Kills = 0;
        DownSeconds = 0f;
        _jolt = _joltSpeed = Vector2.Zero;
    }

    /// <summary>A hit throws the head back and to the side. The aim is left alone.</summary>
    /// <param name="push">Unit direction the hit pushes, to the right and ahead.</param>
    public void Jolt(Vector2 push) => _joltSpeed = new Vector2(-push.Y, -push.X) * JoltSpeed;

    /// <summary>Advances the gun by one step after the player has moved, and fires it.</summary>
    public void Update(in MovementInputState input, float deltaSeconds, PlayerController player, CollisionWorld world, float focalScale,
        PlayerHealth? health = null)
    {
        LastShot = null;
        LastMark = LastMark with { SecondsLeft = MathF.Max(0f, LastMark.SecondsLeft - deltaSeconds) };
        Effects.Update(deltaSeconds);
        Settle(deltaSeconds);
        _casings.Update(deltaSeconds, world, Sounds);

        ChangeGun(input, deltaSeconds);
        if (input.SilencerPressed)
        {
            ChangeSilencer();
        }

        MovementInputState hands = IsSwitching
            ? input with { Aim = false, Fire = false, FirePressed = false, ReloadPressed = false }
            : input;
        Weapon.CounterClimb(-input.PitchDeltaRadians);
        Vector3 eye = Eye(player, world);
        bool isBlocked = Targets.Trace(eye, Vector3.Transform(-Vector3.UnitZ, Facing(player)), RoomMeters) is not null;
        float pace = player.IsSliding || player.IsInAir ? 0f : player.Speed / player.Settings.MovementSpeedMetersPerSecond;
        bool ready = input.Aim || input.Fire || input.FirePressed || input.ReloadPressed || Weapon.IsReloading;
        float carry = player.IsSliding && !ready ? 0.65f : 0f;
        float bob = Weapon.Bob;
        bool fires = Weapon.Update(hands, deltaSeconds, isBlocked, pace, carry, player.Stride);

        if (player.IsSliding && !_sliding)
        {
            Sounds.Play("slide", 0.6f);
        }

        _sliding = player.IsSliding;
        if (_inAir && !player.IsInAir)
        {
            Sounds.Play("land", 0.45f);
        }

        _inAir = player.IsInAir;
        if (!_sliding && !_inAir && player.Speed > 0f && (int)(Weapon.Bob / MathF.PI) != (int)(bob / MathF.PI))
        {
            Sounds.Play(Sounds.Take(Sounds.Indoors(eye) ? Takes.Step : Sounds.StepOutside),
                0.1f + (0.12f * Weapon.Motion), 0.9f);
        }

        // The shot goes where the sights stood, and only then does the recoil move them.
        Quaternion facing = Facing(player);
        if (fires)
        {
            Sounds.PlayerShot(eye, Weapon.ShotSounds, Weapon.IsQuiet, Weapon.Definition.ShotVolume);
            Fire(eye, facing, world, focalScale);
        }

        player.Turn(Weapon.ViewKick.X, Weapon.ViewKick.Y);
        FirstPersonCamera camera = CreateCamera(player, world, focalScale);
        Matrix4x4 eyeToWorld = SlippingGun() * Matrix4x4.CreateFromQuaternion(Orientation(camera.YawRadians, camera.PitchRadians)
                * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, camera.RollRadians))
            * Matrix4x4.CreateTranslation(camera.WorldPosition);
        View.Update(Weapon, deltaSeconds, eyeToWorld, _low);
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
            pitchRadians: player.PitchRadians + Weapon.Drift.Y + (Weapon.Definition.CameraKick * Weapon.Shake * Weapon.Shake) + _jolt.X)
        {
            RollRadians = (FallenRollRadians * down) + _jolt.Y
        };
    }

    private void Settle(float deltaSeconds)
    {
        int steps = Math.Max(1, (int)MathF.Ceiling(deltaSeconds * JoltStepsPerSecond));
        for (int i = 0; i < steps; i++)
        {
            _joltSpeed -= ((_jolt * JoltStiffness) + (_joltSpeed * JoltDamping)) * (deltaSeconds / steps);
            _jolt += _joltSpeed * (deltaSeconds / steps);
        }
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

        WeaponDefinition gun = Weapon.Definition;
        Vector3 direction = Vector3.Transform(Weapon.NextShotDirection(), facing);
        Vector3 muzzle = InWorld(View.MuzzleFromEye);
        float flash = Weapon.IsQuiet ? QuietFlash : gun.Automatic ? AutomaticFlash : gun.Feed == WeaponFeed.Pistol ? PistolFlash : SingleFlash;
        Effects.MuzzleFlash(muzzle, direction, flash * float.Lerp(1f, gun.Automatic ? AimedAutomatic : AimedSingle, Weapon.Aim));
        _casings.Eject(InWorld(View.EjectionFromEye), Vector3.Transform(EjectionVelocity, facing), Sounds.Generation);
        ShotsFired++;
        _struck.Clear();
        for (int i = 0; i < gun.Pellets; i++)
        {
            Vector3 way = gun.Pellets == 1 ? direction : Weapon.Scatter(direction);
            ShotTargets.Hit? met = Targets.Trace(eye, way, RangeMeters);
            if (i == 0)
            {
                LastHit = met;
                LastShot = (eye, way, met?.Distance ?? RangeMeters);
            }

            if (i % 3 == 0)
            {
                Effects.Tracer(muzzle, met?.Point ?? eye + (way * RangeMeters));
            }

            if (met is not ShotTargets.Hit hit)
            {
                continue;
            }

            if (hit.Soldier is null)
            {
                HitScenery?.Invoke(hit.Point);
                Sounds.Impact(hit);
                Effects.Impact(hit.Point, hit.Normal, hit.Surface);
                continue;
            }

            // All pellets in one body count as a single hit.
            float damage = DamageOf(gun, hit);
            int known = 0;
            while (known < _struck.Count && _struck[known].Soldier != hit.Soldier)
            {
                known++;
            }

            if (known < _struck.Count)
            {
                Struck before = _struck[known];
                _struck[known] = before with { Damage = before.Damage + damage, IsHead = before.IsHead || hit.IsHead };
            }
            else
            {
                Sounds.Impact(hit);
                _struck.Add(new Struck(hit.Soldier, damage, hit.IsHead, hit.Point));
            }
        }

        foreach (Struck struck in _struck)
        {
            bool isFatal = struck.Soldier.TakeHit(struck.Damage, struck.IsHead, eye, world);
            Kills += isFatal ? 1 : 0;
            LastMark = (struck.IsHead ? HitMark.Head : isFatal ? HitMark.Kill : HitMark.Body, MarkSeconds);
            Effects.Blood(struck.Point - (direction * 0.05f));
        }

        ShotsHit += _struck.Count > 0 ? 1 : 0;
    }

    private static float DamageOf(WeaponDefinition gun, in ShotTargets.Hit hit)
    {
        if (gun.Pellets == 1)
        {
            return hit.IsHead ? gun.HeadDamage : gun.Damage;
        }

        float force = 1f - ((1f - PelletWeakest) * WeaponMath.Ramp(hit.Distance, PelletWeakensFromMeters, PelletWeakestAtMeters));
        return gun.Damage * force * (hit.IsHead ? PelletHeadFactor : 1f);
    }

    /// <summary>The gun in hand goes down before the one asked for comes up.</summary>
    private void ChangeGun(in MovementInputState input, float deltaSeconds)
    {
        SinceChange += deltaSeconds;
        int held = WantedSlot;
        int wanted = held;
        if (input.WeaponNumber > 0 && Owns(input.WeaponNumber - 1))
        {
            wanted = input.WeaponNumber - 1;
        }
        else if (input.WeaponSteps != 0)
        {
            int way = Math.Sign(input.WeaponSteps);
            do
            {
                wanted = (wanted + way + _weapons.Length) % _weapons.Length;
            }
            while (!_isOwned[wanted] && wanted != held);
        }

        if (wanted != held)
        {
            _next = wanted;
            // While they are still shown they stay, instead of appearing again.
            SinceChange = SinceChange < GunsShownSeconds ? MathF.Min(SinceChange, GunsAppearSeconds) : 0f;
            Sounds.Play("draw", 0.5f);
        }

        if (_next is not int next)
        {
            _low = MathF.Max(0f, _low - (deltaSeconds * RaisePerSecond));
            return;
        }

        _low = MathF.Min(1f, _low + (deltaSeconds * LowerPerSecond));
        if (_low >= 1f)
        {
            if (next != _slot)
            {
                _weapons[next].TakeOver(Weapon);
                _views[next].Snap();
                _slot = next;
            }

            _next = null;
        }
    }

    private Vector3 Eye(PlayerController player, CollisionWorld world) => new(
        player.Position.X,
        world.GroundHeight(player.Position) + player.EyeHeightMeters
            - (Weapon.Motion * (RunLowersMeters + (StepDipMeters * MathF.Cos((2f * Weapon.Bob) - DipsAfterFootfall)))),
        player.Position.Y);

    private Quaternion Facing(PlayerController player) =>
        Orientation(player.YawRadians - Weapon.Drift.X, player.PitchRadians + Weapon.Drift.Y);

    /// <summary>The turn from the space of the eye, which looks along -Z, to the world. Yaw is positive to the right.</summary>
    private static Quaternion Orientation(float yaw, float pitch) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, -yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);
}
