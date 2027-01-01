using System.Numerics;
using Dustline.Engine.Core;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Engine.Rendering;
using Dustline.Engine.Rendering.Cameras;
using Dustline.Engine.Scene;
using Dustline.Game.AI;
using Dustline.Game.Characters.Player;
using Dustline.Game.Characters.Soldiers;
using Dustline.Game.Combat;
using Dustline.Game.Configuration;

namespace Dustline.Game.World;

/// <summary>
/// Owns active simulation state for a playable level session, coordinating the level geometry,
/// collision world, player controller, and camera snapshot creation.
/// </summary>
public sealed class OutpostSession
{
    public OutpostSession(
        LevelData level,
        PlayerMovementSettings? playerSettings = null,
        float horizontalFocalScale = FirstPersonCamera.DefaultHorizontalFocalScale,
        Vector2? spawnPosition = null,
        IReadOnlyList<Soldier>? soldiers = null,
        PlayerCombat? combat = null,
        SetPieces? pieces = null,
        RaidCast? cast = null,
        float spawnYawRadians = 0f)
    {
        Level = level ?? throw new ArgumentNullException(nameof(level));
        bool hasGround = level.StaticGeometry.Count > 0;
        CollisionWorld = new CollisionWorld(level.CollisionBoxes, level.Environment.PlayableHalfExtentMeters,
            hasGround ? OutpostAssets.IndexGround(level) : null,
            hasGround ? OutpostAssets.IndexMountains(level) : null,
            level.Environment.WaterMeters - WadesMeters);
        Player = new PlayerController(playerSettings ?? PlayerMovementSettings.Default, spawnPosition, spawnYawRadians);
        HorizontalFocalScale = horizontalFocalScale;
        Soldiers = soldiers ?? [];
        Combat = combat;
        _pieces = pieces;
        _cast = cast;
        if (combat is not null && pieces is not null)
        {
            combat.HitScenery += pieces.OnHit;
        }

        if (combat is not null)
        {
            Squad = new GuardSquad(Soldiers, CollisionWorld, combat.Targets, combat.Effects, Health, combat.Sounds);
            Sightings = new Sightings(Squad);
            combat.Sounds.StepOutside = level.Environment.SnowCover > 0.5f ? Audio.Takes.StepSnow : Audio.Takes.StepSand;
            combat.Effects.WeatherHere = Weather.Falls(level.Environment) ? new Weather(level.Environment, CollisionWorld) : null;
        }

        RefreshModels();
        foreach (Soldier soldier in Soldiers)
        {
            // The first frame may be drawn before the first step.
            soldier.Update((float)FixedTimestepLoop.DefaultStepSeconds, CollisionWorld, Player.Position);
        }

        combat?.Update(MovementInputState.Zero, (float)FixedTimestepLoop.DefaultStepSeconds, Player, CollisionWorld, HorizontalFocalScale);
    }

    // The player lies still for a moment before the picture goes dark and the level starts over.
    private const float DarkensAfterSeconds = 2.2f;
    private const float RestartsAfterSeconds = 3.2f;
    private const float BrightensForSeconds = 0.7f;
    // One magazine of the guards' own rifle.
    private const int MostRoundsFound = 30;
    private float _brightens;

    public LevelData Level { get; }
    public CollisionWorld CollisionWorld { get; }
    public PlayerController Player { get; }
    public float HorizontalFocalScale { get; set; }
    public IReadOnlyList<Soldier> Soldiers { get; }

    /// <summary>The player's gun, or null for a session without one.</summary>
    public PlayerCombat? Combat { get; }

    public PlayerHealth Health { get; } = new();

    /// <summary>The hostile soldiers' minds, or null for a session without combat.</summary>
    public GuardSquad? Squad { get; }

    /// <summary>Which guards the player has seen, or null for a session without combat.</summary>
    public Sightings? Sightings { get; }

    /// <summary>The waves that attack, or null while the guards go about their day.</summary>
    public WaveMode? Waves { get; private set; }

    /// <summary>The raid under way, or null.</summary>
    public RaidMode? Raid { get; private set; }

    /// <summary>The film that is running, or null while the player plays.</summary>
    public RaidScene? Scene { get; private set; }

    /// <summary>Whether a raid ends, and may begin, with a film.</summary>
    public bool ShowsScenes { get; set; }

    /// <summary>The cameras that watch the place, or null where there are none.</summary>
    public SecurityCameras? Cameras => _pieces?.Cameras;

    /// <summary>What the raid asks for.</summary>
    public RaidPlan RaidPlan => _raidPlan ??= RaidPlan.Load(OutpostAssets.Root, RaidPlan.IsKnown(Level.Name) ? Level.Name : RaidPlan.Missions[0]);

    /// <summary>Null while it is undecided, true once the raid is done or the outpost held, false once the player fell.</summary>
    public bool? Outcome { get; private set; }

    /// <summary>Whether a death decides the game. Otherwise the level starts over by itself.</summary>
    public bool EndsWithDeath { get; set; }

    /// <summary>Seconds since the start.</summary>
    public float PlayedSeconds { get; private set; }

    private readonly SetPieces? _pieces;
    private readonly RaidCast? _cast;
    private RaidPlan.RadioLine? _said;
    private RaidPlan? _raidPlan;
    private bool _hasLeft;
    private DynamicModel[] _soldierModels = [];
    private DynamicModel[] _dynamicModels = [];
    private DynamicModel[] _modelsBehindScope = [];
    private IReadOnlyList<DynamicModel>? _gunModels;
    private readonly BetweenSteps _between = new();
    private Vector2 _turned;

    /// <summary>Advances the simulation by one fixed step.</summary>
    public void StepSimulation(MovementInputState input, float deltaSeconds)
    {
        _between.Remember(BuildStepFrame());
        _turned = Vector2.Zero;
        if (Outcome is not null)
        {
            return;
        }

        bool isInFilm = Scene is not null;
        if (Scene is RaidScene film)
        {
            // The outpost goes on, but the player neither acts nor gets hurt.
            if (film.Update(deltaSeconds, input.AnyPressed))
            {
                // Whoever was speaking stops.
                Combat!.Sounds.Reset();
            }

            Play(film, deltaSeconds);
            input = MovementInputState.Zero;
            Health.Reset();
            if (film.IsOver)
            {
                EndScene();
            }
        }

        PlayedSeconds += isInFilm ? 0f : deltaSeconds;
        if (!Health.IsAlive)
        {
            input = MovementInputState.Zero;
        }

        if (Raid?.Work is not null)
        {
            // Both hands are on the keys.
            input = MovementInputState.Zero;
        }

        if (Combat?.Weapon.IsReloading == true)
        {
            input = input with { CrouchPressed = false };
        }

        var facing = new Vector2(Player.YawRadians, Player.PitchRadians);
        Player.Update(input, deltaSeconds, CollisionWorld, Combat?.Weapon.Aim ?? 0f);
        _turned = new Vector2(Player.YawRadians, Player.PitchRadians) - facing;
        if (Combat is null || Squad is null)
        {
            for (int i = 0; i < Soldiers.Count; i++)
            {
                Soldiers[i].Update(deltaSeconds, CollisionWorld, Player.Position);
            }

            return;
        }

        Squad.Update(Player, deltaSeconds);
        FeelHits();
        Health.Update(deltaSeconds);
        if (Health.IsAlive)
        {
            Waves?.Update(deltaSeconds);
            if (!isInFilm)
            {
                Raid?.Update(input, deltaSeconds);
            }
        }

        _pieces?.Update(deltaSeconds, this);
        if (!isInFilm)
        {
            _pieces?.Act(input, deltaSeconds, this);
        }

        if (Raid is { IsWon: true } && ShowsScenes && !_hasLeft && RaidPlan.Headquarters is not null)
        {
            _hasLeft = true;
            Scene = RaidScene.Closing(RaidPlan);
            _pieces?.TakeOff();
        }

        Outcome = Waves is { IsWon: true } || (Raid is { IsWon: true } && Scene is null) ? true : null;
        if (Health.IsAlive && Waves is null && Squad.TryTakeRounds())
        {
            Combat.Weapon.AddReserve(Math.Min(MostRoundsFound, Combat.Weapon.Definition.MagazineCapacity));
        }

        FallAndStartOver(deltaSeconds);
        Combat.Update(input, deltaSeconds, Player, CollisionWorld, HorizontalFocalScale, Health);
        if (Combat.Models != _gunModels)
        {
            RefreshModels();
        }

        if (Scene is not null)
        {
            // Smoke and dust have to face the camera they are seen through.
            Combat.Effects.Build(SceneCamera(), 0f, 0f, darkness: Scene.Darkness);
        }

        Sightings!.Update(Combat.CreateCamera(Player, CollisionWorld, HorizontalFocalScale), CollisionWorld, deltaSeconds);
        if (Combat.LastShot is (Vector3 origin, Vector3 direction, float distance))
        {
            Squad.OnPlayerShot(origin, direction, distance, Combat.Weapon.Definition.NoiseMeters);
        }
    }

    /// <summary>The guards at their posts and on their rounds.</summary>
    public void StartPatrols(Difficulty difficulty)
    {
        Squad!.Difficulty = difficulty;
        Waves = null;
        Raid = null;
        Combat!.Equip(hasWholeRack: false);
        Restart();
    }

    /// <summary>The raid: the guards at their posts, and goals from the gate to the helicopter.</summary>
    /// <param name="difficulty">How well the guards see and shoot.</param>
    /// <param name="hasOpening">Whether it begins with a flight over the place.</param>
    public void StartRaid(Difficulty difficulty, bool hasOpening = false)
    {
        Squad!.Difficulty = difficulty;
        Waves = null;
        Raid = new RaidMode(this, Squad, RaidPlan, _pieces);
        Combat!.Equip(hasWholeRack: false);
        Restart();
        Scene = hasOpening && ShowsScenes && RaidPlan.Headquarters is not null ? RaidScene.Opening(RaidPlan, _cast) : null;
        if (Scene is not null)
        {
            // The first picture may be drawn before the first step.
            _cast?.Update(Scene, (float)FixedTimestepLoop.DefaultStepSeconds, this);
        }
    }

    /// <summary>An empty outpost that is attacked in waves.</summary>
    public void StartWaves(Difficulty difficulty)
    {
        Squad!.Difficulty = difficulty;
        Waves = new WaveMode(this, Squad, difficulty.Waves);
        Raid = null;
        Combat!.Equip(hasWholeRack: false);
        Restart();
    }

    /// <summary>Everybody back to where they started, unhurt.</summary>
    public void Restart()
    {
        Outcome = null;
        PlayedSeconds = 0f;
        Player.Reset();
        Health.Reset();
        Squad?.Reset();
        Sightings?.Reset();
        Combat?.Reset();
        _pieces?.Reset();
        _cast?.Reset();
        _said = null;
        Scene = null;
        _hasLeft = false;
        _brightens = BrightensForSeconds;
        if (Raid is not null)
        {
            // The player is Kestrel, so nobody waits at the gate.
            foreach (Soldier soldier in Soldiers)
            {
                if (soldier.WatchesPlayer)
                {
                    soldier.Leave();
                }
            }

            Raid = new RaidMode(this, Squad!, RaidPlan, _pieces);
        }

        if (Waves is not null)
        {
            Squad!.Dismiss();
            Waves = new WaveMode(this, Squad, Waves.Waves);
        }

        RefreshModels();
    }

    /// <summary>What lies or flies about has changed.</summary>
    internal void ShowPieces()
    {
        _pieces?.Show();
        RefreshModels();
    }

    /// <summary>Between two waves every crate is filled.</summary>
    internal void Refill()
    {
        _pieces?.Refill();
        RefreshModels();
    }

    /// <summary>Hand grenades and flashbangs, or null where there are none.</summary>
    public Grenades? Grenades => _pieces?.Grenades;

    /// <summary>Crates to search, or null where there are none.</summary>
    public SupplyCrates? Crates => _pieces?.Crates;

    /// <summary>Collects what is drawn after somebody has come or gone.</summary>
    internal void RefreshModels()
    {
        _soldierModels = [.. Soldiers.Where(soldier => soldier.IsPresent).SelectMany(soldier => soldier.Models)];
        _gunModels = Combat?.Models;
        if (_pieces is not null)
        {
            _soldierModels = [.. _soldierModels, .. _pieces.Models];
        }

        _dynamicModels = [.. _soldierModels, .. _gunModels ?? []];
        _modelsBehindScope = [.. _soldierModels, .. Combat?.ModelsBehindScope ?? []];
    }

    /// <summary>How strong an explosion is.</summary>
    /// <param name="ReachMeters">Beyond this it does no harm.</param>
    /// <param name="ToPlayer">Damage to the player at its middle.</param>
    /// <param name="ToGuards">Damage to guards at its middle.</param>
    /// <param name="HeardMeters">How far away guards come to look.</param>
    /// <param name="Loudness">Of its sound.</param>
    internal readonly record struct Blast(float ReachMeters, float ToPlayer, float ToGuards, float HeardMeters, float Loudness);

    // The charge at the truck has 1.6 times the strength of the old game's grenade, a drum a little less than one.
    internal static readonly Blast TruckBlast = new(8.2f, 96f, 272f, 80f, 1f);
    internal static readonly Blast DrumBlast = new(5.5f, 55f, 170f, 60f, 0.7f);
    private const float BlastFeltMeters = 22f;

    /// <summary>An explosion: it hurts whoever stands in the open near it, is heard, sets off drums and shakes the player.</summary>
    internal void BlowUp(Vector3 at, Blast blast)
    {
        float reachMeters = blast.ReachMeters;
        Vector3 middle = at + new Vector3(0f, 0.7f, 0f);
        bool Reaches(Vector3 place) => Vector3.Distance(middle, place) < reachMeters && CollisionWorld.IsLineClear(middle, place);
        Combat!.Effects.Blast(at);
        _pieces?.OnBlast(at, reachMeters * 0.7f);
        Combat.Sounds.PlayAt(Combat.Sounds.Roll() < 0.5f ? "boom0" : "boom1", at, blast.Loudness, 32f);
        Squad!.Hear(at, blast.HeardMeters);
        foreach (Guard guard in Squad.Guards)
        {
            Vector3 chest = guard.Body.Feet + new Vector3(0f, 1.1f, 0f);
            if (guard.Body.IsAlive && Reaches(chest))
            {
                guard.Body.TakeHit(blast.ToGuards * (1f - (Vector3.Distance(middle, chest) / reachMeters)), false, at, CollisionWorld);
            }
        }

        Vector3 eye = Squad.PlayerEye;
        float distance = Vector3.Distance(middle, eye);
        if (Reaches(eye))
        {
            Health.Hurt(blast.ToPlayer * (1f - (distance / reachMeters)), at);
        }

        if (distance < BlastFeltMeters)
        {
            var away = Vector2.Normalize(Player.Position - new Vector2(at.X, at.Z) + new Vector2(0f, 0.001f));
            Combat.Jolt(new Vector2(Vector2.Dot(away, Engine.Mathematics.PlanarOrientation.GetRight(Player.YawRadians)), Vector2.Dot(away, Player.Forward))
                * (1f - (distance / BlastFeltMeters)));
        }
    }

    /// <summary>Whatever has just hit the player shoves them and jolts their view.</summary>
    private void FeelHits()
    {
        if (!Health.IsAlive || Health.SecondsSinceHurt > 0f)
        {
            return;
        }

        foreach (ref readonly PlayerHealth.Wound wound in Health.Wounds)
        {
            var away = Player.Position - new Vector2(wound.From.X, wound.From.Z);
            if (wound.Strength == 1f && away.LengthSquared() > 1e-6f)
            {
                away = Vector2.Normalize(away);
                Player.Shove(away);
                Combat!.Jolt(new Vector2(Vector2.Dot(away, Engine.Mathematics.PlanarOrientation.GetRight(Player.YawRadians)), Vector2.Dot(away, Player.Forward)));
            }
        }
    }

    private void FallAndStartOver(float deltaSeconds)
    {
        _brightens = MathF.Max(0f, _brightens - deltaSeconds);
        if (!Health.IsAlive)
        {
            Combat!.DownSeconds += deltaSeconds;
            if (EndsWithDeath && Combat.DownSeconds >= DarkensAfterSeconds)
            {
                Outcome = false;
            }
            else if (Combat.DownSeconds >= RestartsAfterSeconds)
            {
                Restart();
            }
        }

        Combat!.Darkness = MathF.Max(_brightens / BrightensForSeconds,
            (Combat.DownSeconds - DarkensAfterSeconds) / (RestartsAfterSeconds - DarkensAfterSeconds));
    }

    /// <summary>The outpost behind the menus, without the player's gun.</summary>
    /// <param name="isOverview">From above the gate, drifting slowly, instead of from the street.</param>
    /// <param name="seconds">Time that moves the view.</param>
    public RenderFrameState BuildMenuFrame(bool isOverview, float seconds)
    {
        if (Array.IndexOf(RaidPlan.Missions, Level.Name) > 0 && RaidPlan.Opening is [RaidPlan.Shot shot, ..])
        {
            // Any other place shows itself as in its film.
            var from = new Vector3(shot.From[0], shot.From[1], shot.From[2]);
            var aim = new Vector3(shot.To[0], shot.To[1], shot.To[2]);
            return new RenderFrameState(RaidScene.LookAt(from + new Vector3(MathF.Sin(seconds * 0.1f) * 1.5f, 0f, 0f), aim, shot.ViewDegrees), CollisionWorld.Boxes, _soldierModels);
        }

        // Seen through the 60 degrees of the Rust game's menus. From its place behind the title the fuel truck would fill the picture.
        const float focalScale = 0.487f;
        Vector2 place = isOverview ? new Vector2(-7f, 41f) : new Vector2(1.6f, 28.5f);
        float yaw = isOverview ? 0.14f - (MathF.Sin(seconds * 0.1f) * 0.05f) : 0.02f;
        var camera = new FirstPersonCamera(place, isOverview ? 7.5f : CollisionWorld.GroundHeight(place) + 3.1f, yaw, focalScale, pitchRadians: isOverview ? -0.17f : -0.04f);
        return new RenderFrameState(camera, CollisionWorld.Boxes, _soldierModels);
    }

    /// <summary>
    /// Creates a backend-agnostic frame snapshot for the active renderer. It holds until the next one is built.
    /// </summary>
    /// <param name="part">How much of the last step is shown, from 0 to 1.</param>
    /// <param name="look">How far the mouse has turned the view right and up since that step, in radians.</param>
    public RenderFrameState BuildRenderFrame(float part = 1f, Vector2 look = default)
    {
        RenderFrameState now = BuildStepFrame();
        if (!Health.IsAlive || Scene is not null)
        {
            look = Vector2.Zero;
        }

        float limit = Player.Settings.PitchLimitRadians;
        look.Y = Math.Clamp(Player.PitchRadians + look.Y, -limit, limit) - Player.PitchRadians;
        return part >= 1f && look == Vector2.Zero ? now : _between.Blend(now, part, _turned, look);
    }

    /// <summary>Cuts the film short.</summary>
    public void SkipScene()
    {
        if (Scene?.Update(0f, isSkipped: true) == true)
        {
            Combat!.Sounds.Reset();
        }
    }

    /// <summary>Moves whoever is in the film, and has the last word said on the way home.</summary>
    private void Play(RaidScene film, float deltaSeconds)
    {
        if (film.IsOpening)
        {
            _cast?.Update(film, deltaSeconds, this);
        }
        else if (film.Line is RaidPlan.RadioLine line && line != _said)
        {
            _said = line;
            Combat!.Sounds.Speak(line.Voice);
        }
    }

    private void EndScene()
    {
        if (Scene!.IsOpening)
        {
            Combat!.Sounds.Play("draw", 0.5f);
        }

        Scene = null;
    }

    private FirstPersonCamera SceneCamera() => Scene!.CreateCamera(Combat!.CreateCamera(Player, CollisionWorld, HorizontalFocalScale),
        _pieces?.HelicopterMiddle ?? default, CollisionWorld.RayDistance, CollisionWorld.GroundHeight);

    /// <summary>From the player's eyes to right before a screen.</summary>
    private FirstPersonCamera LeanTo(Vector3 middle, Vector3 faces, float part)
    {
        FirstPersonCamera eye = Combat!.CreateCamera(Player, CollisionWorld, HorizontalFocalScale);
        Vector3 from = Vector3.Lerp(eye.WorldPosition, middle + (faces * ScreenMeters), part);
        float turn = MathF.IEEERemainder(MathF.Atan2(-faces.X, faces.Z) - eye.YawRadians, MathF.Tau);
        return new FirstPersonCamera(new Vector2(from.X, from.Z), from.Y, eye.YawRadians + (turn * part), eye.HorizontalFocalScale, pitchRadians: eye.PitchRadians * (1f - part));
    }

    /// <summary>The place from straight above, as a satellite sees it now. North is up.</summary>
    /// <param name="widthMeters">How much of it fits from left to right.</param>
    public RenderFrameState BuildMapFrame(float widthMeters)
    {
        Vector2 at = Player.Position;
        var camera = new FirstPersonCamera(at, CollisionWorld.GroundHeight(at) + MapMeters, 0f, MapMeters / widthMeters, 20f, MapMeters + 60f, -(MathF.PI / 2f) + 0.0005f);
        return new RenderFrameState(camera, CollisionWorld.Boxes, _soldierModels) { IsHazeless = true };
    }

    /// <summary>How high over the ground <see cref="BuildMapFrame"/> looks down from.</summary>
    public const float MapMeters = 260f;
    private const float ScreenMeters = 0.3f;
    private const float WadesMeters = 0.5f;

    private RenderFrameState BuildStepFrame()
    {
        if (Scene is not null)
        {
            DynamicModel[] shown = Scene.IsInBriefing ? [] : _soldierModels;
            return new RenderFrameState(SceneCamera(), CollisionWorld.Boxes, _cast is null ? shown : [.. shown, .. _cast.Shown(Scene)]) { Sprites = Combat!.Effects.Sprites };
        }

        if (Raid is { AtScreen: > 0f, Screen: (Vector3 middle, Vector3 faces) } && Combat is not null)
        {
            return new RenderFrameState(LeanTo(middle, faces, Raid.AtScreen), CollisionWorld.Boxes, _soldierModels) { Sprites = Combat.Effects.Sprites };
        }

        if (Combat is not null)
        {
            return new RenderFrameState(
                Combat.CreateCamera(Player, CollisionWorld, HorizontalFocalScale), CollisionWorld.Boxes, Combat.Weapon.IsScoped ? _modelsBehindScope : _dynamicModels)
            {
                Sprites = Combat.Effects.Sprites,
                ViewModelFieldOfViewRadians = Combat.GunFieldOfViewRadians
            };
        }

        var camera = new FirstPersonCamera(
            Player.Position,
            Player.EyeHeightMeters + CollisionWorld.GroundHeight(Player.Position),
            Player.YawRadians,
            HorizontalFocalScale,
            pitchRadians: Player.PitchRadians);

        return new RenderFrameState(camera, CollisionWorld.Boxes, _dynamicModels);
    }
}
