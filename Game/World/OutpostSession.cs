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

        _soldierModels = [.. Soldiers.SelectMany(soldier => soldier.Models)];
        _dynamicModels = [.. _soldierModels, .. combat?.Models ?? []];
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
    private float _brightens;

    public LevelData Level { get; }
    public CollisionWorld CollisionWorld { get; }
    public PlayerController Player { get; }
    public float HorizontalFocalScale { get; }
    public IReadOnlyList<Soldier> Soldiers { get; }

    /// <summary>The player's gun, or null for a session without one.</summary>
    public PlayerCombat? Combat { get; }

    public PlayerHealth Health { get; } = new();

    /// <summary>The hostile soldiers' minds, or null for a session without combat.</summary>
    public GuardSquad? Squad { get; }

    /// <summary>Which guards the player has seen, or null for a session without combat.</summary>
    public Sightings? Sightings { get; }

    private readonly DynamicModel[] _soldierModels;
    private readonly DynamicModel[] _dynamicModels;

    /// <summary>Advances the simulation by one fixed step.</summary>
    public void StepSimulation(MovementInputState input, float deltaSeconds)
    {
        if (!Health.IsAlive)
        {
            input = MovementInputState.Zero;
        }

        if (Combat?.Weapon.IsReloading == true)
        {
            input = input with { Sprint = false, CrouchPressed = false };
        }

        Player.Update(input, deltaSeconds, CollisionWorld, Combat?.Weapon.Aim ?? 0f);
        if (Combat is null || Squad is null)
        {
            for (int i = 0; i < Soldiers.Count; i++)
            {
                Soldiers[i].Update(deltaSeconds, CollisionWorld, Player.Position);
            }

            return;
        }

        Squad.Update(Player, deltaSeconds);
        Health.Update(deltaSeconds);
        if (Health.IsAlive && Squad.TryTakeRounds())
        {
            Combat.Weapon.AddReserve(Combat.Weapon.Definition.MagazineCapacity);
        }

        FallAndStartOver(deltaSeconds);
        Combat.Update(input, deltaSeconds, Player, CollisionWorld, HorizontalFocalScale, Health);
        Sightings!.Update(Combat.CreateCamera(Player, CollisionWorld, HorizontalFocalScale), CollisionWorld, deltaSeconds);
        if (Combat.LastShot is (Vector3 origin, Vector3 direction, float distance))
        {
            Squad.OnPlayerShot(origin, direction, distance, Combat.Weapon.Definition.NoiseMeters);
        }
    }

    /// <summary>Everybody back to where they started, unhurt.</summary>
    public void Restart()
    {
        Player.Reset();
        Health.Reset();
        Squad?.Reset();
        Sightings?.Reset();
        Combat?.Reset();
        _brightens = BrightensForSeconds;
    }

    private void FallAndStartOver(float deltaSeconds)
    {
        _brightens = MathF.Max(0f, _brightens - deltaSeconds);
        if (!Health.IsAlive)
        {
            Combat!.DownSeconds += deltaSeconds;
            if (Combat.DownSeconds >= RestartsAfterSeconds)
            {
                Restart();
            }
        }

        Combat!.Darkness = MathF.Max(_brightens / BrightensForSeconds,
            (Combat.DownSeconds - DarkensAfterSeconds) / (RestartsAfterSeconds - DarkensAfterSeconds));
    }

    /// <summary>The outpost behind the start menu, without the player's gun.</summary>
    public RenderFrameState BuildMenuFrame()
    {
        var place = new Vector2(7.5f, 24f);
        var camera = new FirstPersonCamera(place, CollisionWorld.GroundHeight(place) + 3.1f, -0.42f, HorizontalFocalScale, pitchRadians: -0.04f);
        return new RenderFrameState(camera, CollisionWorld.Boxes, _soldierModels);
    }

    /// <summary>
    /// Creates an immutable, backend-agnostic frame snapshot for the active renderer.
    /// </summary>
    public RenderFrameState BuildRenderFrame()
    {
        if (Combat is not null)
        {
            return new RenderFrameState(
                Combat.CreateCamera(Player, CollisionWorld, HorizontalFocalScale), CollisionWorld.Boxes, _dynamicModels)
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
