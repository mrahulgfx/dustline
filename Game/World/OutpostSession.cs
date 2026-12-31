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
        PlayerCombat? combat = null)
    {
        Level = level ?? throw new ArgumentNullException(nameof(level));
        bool hasGround = level.StaticGeometry.Count > 0;
        CollisionWorld = new CollisionWorld(level.CollisionBoxes, level.Environment.PlayableHalfExtentMeters,
            hasGround ? OutpostAssets.IndexGround(level) : null,
            hasGround ? OutpostAssets.IndexMountains(level) : null);
        Player = new PlayerController(playerSettings ?? PlayerMovementSettings.Default, spawnPosition);
        HorizontalFocalScale = horizontalFocalScale;
        Soldiers = soldiers ?? [];
        Combat = combat;
        if (combat is not null)
        {
            Squad = new GuardSquad(Soldiers, CollisionWorld, combat.Targets, combat.Effects, Health, combat.Sounds);
            Sightings = new Sightings(Squad);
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

    /// <summary>Null while it is undecided, true once the outpost held, false once the player fell.</summary>
    public bool? Outcome { get; private set; }

    /// <summary>Whether a death decides the game. Otherwise the level starts over by itself.</summary>
    public bool EndsWithDeath { get; set; }

    /// <summary>Seconds since the start.</summary>
    public float PlayedSeconds { get; private set; }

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

        PlayedSeconds += deltaSeconds;
        if (!Health.IsAlive)
        {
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
        }

        Outcome = Waves is { IsWon: true } ? true : null;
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
        Combat!.Equip(hasWholeRack: false);
        Restart();
    }

    /// <summary>An empty outpost that is attacked in waves.</summary>
    public void StartWaves(Difficulty difficulty)
    {
        Squad!.Difficulty = difficulty;
        Waves = new WaveMode(this, Squad, difficulty.Waves);
        Combat!.Equip(hasWholeRack: true);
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
        _brightens = BrightensForSeconds;
        if (Waves is not null)
        {
            Squad!.Dismiss();
            Waves = new WaveMode(this, Squad, Waves.Waves);
        }

        RefreshModels();
    }

    /// <summary>Collects what is drawn after somebody has come or gone.</summary>
    internal void RefreshModels()
    {
        _soldierModels = [.. Soldiers.Where(soldier => soldier.IsPresent).SelectMany(soldier => soldier.Models)];
        _gunModels = Combat?.Models;
        _dynamicModels = [.. _soldierModels, .. _gunModels ?? []];
        _modelsBehindScope = [.. _soldierModels, .. Combat?.ModelsBehindScope ?? []];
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
        // Places and headings of the Rust game's menus, seen through its 60 degrees.
        const float focalScale = 0.487f;
        Vector2 place = isOverview ? new Vector2(-7f, 41f) : new Vector2(7.5f, 24f);
        float yaw = isOverview ? 0.14f - (MathF.Sin(seconds * 0.1f) * 0.05f) : -0.42f;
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
        if (!Health.IsAlive)
        {
            look = Vector2.Zero;
        }

        float limit = Player.Settings.PitchLimitRadians;
        look.Y = Math.Clamp(Player.PitchRadians + look.Y, -limit, limit) - Player.PitchRadians;
        return part >= 1f && look == Vector2.Zero ? now : _between.Blend(now, part, _turned, look);
    }

    private RenderFrameState BuildStepFrame()
    {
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
