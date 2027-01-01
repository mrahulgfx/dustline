using System.Numerics;
using Dustline.Engine.Animation;
using Dustline.Engine.Input;
using Dustline.Engine.Navigation;
using Dustline.Engine.Physics;
using Dustline.Game.AI;
using Dustline.Game.Characters.Player;
using Dustline.Game.Characters.Soldiers;
using Dustline.Game.Combat;
using Dustline.Game.Weapons;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

/// <summary>Checks how guards find their way, notice, search, fight and lose the player, and what happens at the end.</summary>
internal static class GuardTests
{
    private const float Step = 1f / 60f;

    public static void Register(TestRunner runner)
    {
        runner.Run("Routes: whoever leans on a wall walks away from it or round it, never through it", WallsAreNotWalkedThrough);
        runner.Run("Routes lead round walls and never through them", RoutesAreWalkable);
        runner.Run("The lookup of nearby boxes agrees with a look at all of them", LookupMissesNothing);
        runner.Run("Every guard of the outpost can walk to the player and back", GuardsAreNotCutOff);
        runner.Run("Guards see ahead, not behind them or through walls", SightHasLimits);
        runner.Run("A shot in the distance brings guards to look, one close by starts a fight", GuardsHear);
        runner.Run("Guards fight, keep the approved speeds, stay out of walls and allocate nothing", FightIsSound);
        runner.Run("A guard who is hit reels for two seconds, stumbles away from the shot, cannot fire, and then fights on", HitGuardsReel);
        runner.Run("A guard who loses the player searches and goes back to the post", GuardsGiveUp);
        runner.Run("Walls stop their bullets, wounds heal, and death starts the level over", PlayerIsMortal);
        runner.Run("A soldier's reload keeps the right hand on the rifle and brings the left one back", ReloadIsSound);
    }

    private static readonly Lazy<CollisionWorld> Outpost = new(() => new OutpostSession(OutpostAssets.LoadLevel()).CollisionWorld);

    // A plain floor, with whatever a test wants on it. The player stands at the origin.
    internal static OutpostSession NewScene(Vector2[] places, float yawDegrees, params AxisAlignedBox[] boxes)
    {
        OutpostCharacters characters = SoldierTests.Characters.Value;
        string root = OutpostAssets.Root;
        var clips = MovementClips.Load(Path.Combine(root, "Animations", "soldier_moves.bin"));
        var grip = WeaponGrip.Load(Path.Combine(root, "Data", "Weapons", "m4a1-grip.json"));
        Skeleton skeleton = characters.Models[2].Skeleton!;
        Soldier[] soldiers = [.. places.Select(place => new Soldier(new SoldierRig(skeleton, characters.Models[0].Skeleton!, grip, clips), skeleton, 2, 0,
            new SoldierPlacement.Entry("guard", [place.X, place.Y], yawDegrees, Hostile: true)))];
        var targets = new ShotTargets(soldiers);
        var gun = new PlayerWeapon(WeaponDefinition.Load(Path.Combine(root, "Data", "Weapons", "m4a1.json")));
        var combat = new PlayerCombat(gun, new FirstPersonWeapon(CombatTests.View.Value, gun.Definition, 0), new ShellCasings(0), targets);
        return new OutpostSession(new Dustline.Engine.Scene.LevelData("scene", boxes), spawnPosition: Vector2.Zero, soldiers: soldiers, combat: combat);
    }

    private static void WallsAreNotWalkedThrough()
    {
        foreach (float thick in (float[])[0.15f, 1.2f])
        {
            var world = new CollisionWorld([new AxisAlignedBox(new Vector3(-thick, 0f, -5f), new Vector3(0f, 3f, 5f))], 20f);
            var grid = new NavigationGrid(world);
            // The player may stand this close, which is nearer than routes go.
            var leans = new Vector2(0.302f, 0f);
            var route = new List<Vector2>();
            grid.FindRoute(leans, new Vector2(-4f, 0f), route);
            TestRunner.AssertTrue(!grid.HasClearWalk(leans, new Vector2(-4f, 0f)) && route.Count > 1, $"The way through {thick} m of wall counts as clear.");
            TestRunner.AssertTrue(grid.HasClearWalk(leans, new Vector2(4f, 0f)), "Away from the wall it is clear.");
        }
    }

    private static void Run(OutpostSession session, float seconds, Action? check = null)
    {
        for (int i = 0; i < seconds / Step; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
            check?.Invoke();
        }
    }

    private static void RoutesAreWalkable()
    {
        var world = new CollisionWorld([new AxisAlignedBox(new(-5f, 0f, -1f), new(5f, 3f, 1f))], 20f);
        var grid = new NavigationGrid(world);
        var route = new List<Vector2>();
        grid.FindRoute(new(0f, -4f), new(0f, 4f), route);
        TestRunner.AssertTrue(route.Count >= 2, "The way leads round the wall.");
        Vector2 at = new(0f, -4f);
        foreach (Vector2 corner in route)
        {
            TestRunner.AssertTrue(grid.HasClearWalk(at, corner), $"The route cuts a corner on the way to {corner}.");
            at = corner;
        }

        TestRunner.AssertTrue(Vector2.Distance(at, new(0f, 4f)) < 0.5f, "The route ends at its goal.");
        TestRunner.AssertTrue(!grid.IsBlocked(grid.FindFree(Vector2.Zero)), "The nearest free place is free.");

        // A closed room has no way in.
        var room = new NavigationGrid(new CollisionWorld(
        [
            new(new(-4f, 0f, -4f), new(4f, 3f, -3f)), new(new(-4f, 0f, 3f), new(4f, 3f, 4f)),
            new(new(-4f, 0f, -4f), new(-3f, 3f, 4f)), new(new(3f, 0f, -4f), new(4f, 3f, 4f))
        ], 20f));
        room.FindRoute(new(10f, 0f), Vector2.Zero, route);
        TestRunner.AssertTrue(route.Count == 0, "Nobody walks into a closed room.");
    }

    private static void LookupMissesNothing()
    {
        CollisionWorld world = Outpost.Value;
        var dice = new Random(2);
        for (int i = 0; i < 40_000; i++)
        {
            Vector2 place = (new Vector2(dice.NextSingle(), dice.NextSingle()) - new Vector2(0.5f)) * 2f * world.WorldHalfExtentMeters;
            float radius = i % 2 == 0 ? 0.35f : 1f;
            bool isSolid = world.Boxes.Any(box => box.IntersectsVerticalColumn(place, radius, 1.8f, world.GroundHeight(place)));
            TestRunner.AssertTrue(!isSolid || world.IsBlocked(place, radius, 1.8f), $"The box at {place} was missed.");
        }
    }

    private static void GuardsAreNotCutOff()
    {
        var grid = new NavigationGrid(Outpost.Value);
        var placement = SoldierPlacement.Load(Path.Combine(OutpostAssets.Root, "Maps", "Outpost07", "characters.json"));
        Vector2 start = PlayerMovementSettings.Default.DefaultSpawnPosition;
        var route = new List<Vector2>();
        TestRunner.AssertTrue(placement.Soldiers.Count(soldier => soldier.Hostile) >= 5, "The outpost is manned.");
        foreach (var soldier in placement.Soldiers)
        {
            foreach (float[] point in soldier.Route is null ? [soldier.Position] : soldier.Route.Append(soldier.Position))
            {
                var place = new Vector2(point[0], point[1]);
                TestRunner.AssertTrue(!grid.IsBlocked(place), $"Nobody fits at {place}.");
                grid.FindRoute(place, start, route);
                TestRunner.AssertTrue(route.Count > 0, $"There is no way from {place} to the gate.");
            }

            TestRunner.AssertTrue(!soldier.Hostile || Vector2.Distance(new(soldier.Position[0], soldier.Position[1]), start) > 18f,
                "Nobody may see the player before the first step.");
        }
    }

    private static void SightHasLimits()
    {
        // Yaw 0 faces +Z: from z = -10 the player is straight ahead, from z = 10 right behind.
        OutpostSession ahead = NewScene([new(0f, -10f)], 0f);
        Run(ahead, 3f);
        TestRunner.AssertTrue(ahead.Squad!.Guards[0].Alert == GuardAlert.Fight, "A guard must notice somebody in front of them.");

        OutpostSession behind = NewScene([new(0f, 10f)], 0f);
        Run(behind, 3f);
        TestRunner.AssertTrue(behind.Squad!.Guards[0].Alert == GuardAlert.Calm, "A guard must not see behind.");

        OutpostSession walled = NewScene([new(0f, -10f)], 0f, new AxisAlignedBox(new(-8f, 0f, -6f), new(8f, 3f, -5f)));
        Run(walled, 3f);
        TestRunner.AssertTrue(walled.Squad!.Guards[0].Alert == GuardAlert.Calm, "A guard must not see through a wall.");

        OutpostSession far = NewScene([new(0f, -25f)], 0f);
        Run(far, 3f);
        TestRunner.AssertTrue(far.Squad!.Guards[0].Awareness == 0f, "Nobody is noticed from 25 m.");
    }

    private static void GuardsHear()
    {
        OutpostSession session = NewScene([new(0f, 15f), new(4f, 40f), new(0f, 90f)], 0f);
        session.StepSimulation(MovementInputState.Zero with { Fire = true, FirePressed = true }, Step);
        Guard[] guards = session.Squad!.Guards;
        TestRunner.AssertTrue(guards[0].Alert == GuardAlert.Fight, "15 m away, a shot means a fight.");
        TestRunner.AssertTrue(guards[1].Alert == GuardAlert.Search, "40 m away, it is worth a look.");
        TestRunner.AssertTrue(guards[2].Alert == GuardAlert.Calm, "90 m away nobody hears it.");
    }

    private static void FightIsSound()
    {
        OutpostSession session = NewScene([new(-3f, -14f), new(3f, -16f), new(0f, -20f)], 0f,
            new AxisAlignedBox(new(-6f, 0f, -9f), new(-3f, 1.2f, -8f)), new AxisAlignedBox(new(2f, 0f, -11f), new(5f, 1.2f, -10f)));
        Guard[] guards = session.Squad!.Guards;
        Run(session, 1.5f);
        bool hasRun = false;
        bool hasKnelt = false;
        bool hasReloaded = false;
        var before = new Vector2[guards.Length];
        long allocated = 0;
        for (int i = 0; i < 3600; i++)
        {
            // The player endures it, so that the fight goes on.
            session.Health.Reset();
            for (int g = 0; g < guards.Length; g++)
            {
                before[g] = guards[g].Body.Position;
            }

            long start = GC.GetAllocatedBytesForCurrentThread();
            session.StepSimulation(MovementInputState.Zero, Step);
            // The first seconds also load code that has not run before.
            allocated += i < 600 ? 0 : GC.GetAllocatedBytesForCurrentThread() - start;
            for (int g = 0; g < guards.Length; g++)
            {
                Soldier body = guards[g].Body;
                float speed = Vector2.Distance(before[g], body.Position) / Step;
                // Making room for each other adds up to 1.2 m/s for a moment.
                TestRunner.AssertTrue(speed < 3.1f + 1.3f && body.Velocity.Length() < 3.11f, $"A guard ran at {speed} m/s.");
                TestRunner.AssertTrue(!session.CollisionWorld.IsBlocked(body.Position, 0.29f, 1.8f), "A guard stands in a wall.");
                (float left, float right) = body.Rig.GripErrors;
                TestRunner.AssertTrue(left < 0.005f && right < 0.005f, $"A hand left the rifle by {MathF.Max(left, right)} m.");
                hasRun |= guards[g].Fight.IsRunning && speed > 2f;
                hasKnelt |= guards[g].Fight.IsInCover && body.Rig.IsKneeling;
                hasReloaded |= guards[g].Fight.IsReloading;
            }
        }

        TestRunner.AssertTrue(session.Squad.ShotsFired > 40, $"They fired only {session.Squad.ShotsFired} shots in a minute.");
        TestRunner.AssertTrue(hasRun && hasKnelt && hasReloaded, $"Ran {hasRun}, knelt behind cover {hasKnelt}, reloaded {hasReloaded}.");
        TestRunner.AssertTrue(allocated == 0, $"A minute of fighting allocated {allocated} bytes.");
    }

    private static void HitGuardsReel()
    {
        // Two guards in the open, in the middle of the fight. One is hit, from the front and from the side.
        foreach (Vector3 shooter in new Vector3[] { new(0f, 1.6f, 0f), new(12f, 1.6f, -9f) })
        {
            OutpostSession session = NewScene([new(0f, -9f), new(4f, -9f)], 0f);
            Guard hit = session.Squad!.Guards[0];
            for (int i = 0; i < 1200 && !hit.Fight.IsFiring; i++)
            {
                session.Health.Reset();
                session.StepSimulation(MovementInputState.Zero, Step);
            }

            TestRunner.AssertTrue(hit.Fight.IsFiring, "The guard never fired.");
            Soldier body = hit.Body;
            Vector2 from = body.Position;
            Vector2 away = Vector2.Normalize(from - new Vector2(shooter.X, shooter.Z));
            body.TakeHit(36f, isHead: false, shooter, session.CollisionWorld);
            float reeled = 0f, fastest = 0f, lowest = float.MaxValue;
            for (int i = 0; i < 180 && (i < 5 || body.IsStaggering); i++)
            {
                session.Health.Reset();
                Vector2 before = body.Position;
                session.StepSimulation(MovementInputState.Zero, Step);
                reeled += Step;
                fastest = MathF.Max(fastest, Vector2.Distance(before, body.Position) / Step);
                lowest = MathF.Min(lowest, body.Rig.Global[body.Rig.HeadBone].Translation.Y);
                (float left, float right) = body.Rig.GripErrors;
                TestRunner.AssertTrue(!body.IsStaggering || !hit.Fight.IsFiring, "They fired while they reeled.");
                TestRunner.AssertTrue(left < 0.01f && right < 0.01f, $"A hand left the rifle by {MathF.Max(left, right)} m.");
            }

            Vector2 stumbled = body.Position - from;
            TestRunner.AssertTrue(reeled is > 1.9f and < 2.2f, $"They reeled for {reeled} s.");
            TestRunner.AssertTrue(Vector2.Dot(stumbled, away) is > 0.25f and < 0.7f, $"They stumbled by {stumbled}, away is {away}.");
            // As fast as they ever sidestep in a fight, and room made for others.
            TestRunner.AssertTrue(fastest < 1.16f, $"They stumbled at {fastest} m/s.");
            TestRunner.AssertTrue(lowest < 1.42f, $"The head only came down to {lowest} m.");

            int shots = session.Squad.ShotsFired;
            bool fights = false;
            for (int i = 0; i < 900 && !fights; i++)
            {
                session.Health.Reset();
                session.StepSimulation(MovementInputState.Zero, Step);
                fights = hit.Fight.IsFiring;
            }

            TestRunner.AssertTrue(fights, "They never fought again.");
        }
    }

    private static void GuardsGiveUp()
    {
        OutpostSession session = NewScene([new(0f, -10f)], 0f, new AxisAlignedBox(new(-30f, 0f, 3f), new(30f, 3f, 4f)));
        Guard guard = session.Squad!.Guards[0];
        Run(session, 2.5f);
        TestRunner.AssertTrue(guard.Alert == GuardAlert.Fight, "The fight has begun.");
        // The player is suddenly far away behind the wall.
        session.Player.Push(new Vector2(100f, 0f), new CollisionWorld([]));
        session.Player.Push(new Vector2(0f, 60f), new CollisionWorld([]));
        session.Health.Reset();
        bool hasSearched = false;
        Run(session, 90f, () => hasSearched |= guard.Alert == GuardAlert.Search);
        TestRunner.AssertTrue(hasSearched, "They look for the player first.");
        TestRunner.AssertTrue(guard.Alert == GuardAlert.Calm, "In the end they give up.");
        TestRunner.AssertTrue(Vector2.Distance(guard.Body.Position, new(0f, -10f)) < 0.5f, $"They go back to the post, not to {guard.Body.Position}.");
    }

    private static void PlayerIsMortal()
    {
        var health = new PlayerHealth();
        health.Hurt(30f, Vector3.Zero);
        health.Update(3.9f);
        TestRunner.AssertTrue(health.Health == 70f, "Wounds do not heal at once.");
        for (int i = 0; i < 300; i++)
        {
            health.Update(Step);
        }

        TestRunner.AssertTrue(health.Health % 25f == 0f, "They heal after a while.");

        OutpostSession session = NewScene([new(-2f, -9f), new(2f, -9f), new(0f, -11f)], 0f);
        Vector2 start = session.Player.Position;
        float lowestEye = float.MaxValue;
        bool hasFallen = false;
        for (int i = 0; i < 3600 && !(hasFallen && session.Health.IsAlive); i++)
        {
            session.StepSimulation(MovementInputState.Zero with { MoveAxes = new(0.2f, 0f) }, Step);
            hasFallen |= !session.Health.IsAlive;
            lowestEye = MathF.Min(lowestEye, session.BuildRenderFrame().Camera.EyeHeightMeters);
        }

        TestRunner.AssertTrue(hasFallen, "Three guards nine meters away kill somebody who does nothing.");
        TestRunner.AssertTrue(lowestEye < 0.4f, "The player falls to the ground.");
        TestRunner.AssertTrue(session.Health.Health == 100f && Vector2.Distance(session.Player.Position, start) < 0.1f
            && session.Squad!.Guards.All(guard => guard.Alert == GuardAlert.Calm && Vector2.Distance(guard.Body.Position, new(0f, -10f)) < 2.5f),
            "The level starts over.");

        // Taking the rounds of a fallen guard, once.
        OutpostSession fallen = NewScene([new(0.9f, 0.4f)], 0f);
        int reserve = fallen.Combat!.Weapon.Reserve;
        fallen.Squad!.Guards[0].Body.TakeHit(100f, true, Vector3.UnitZ, fallen.CollisionWorld);
        Run(fallen, 1f);
        TestRunner.AssertTrue(fallen.Combat.Weapon.Reserve == reserve + 30, "A fallen guard leaves one magazine.");
    }

    private static void ReloadIsSound()
    {
        OutpostCharacters characters = SoldierTests.Characters.Value;
        SoldierRig rig = SoldierTests.NewRig();
        float leftBest = float.MaxValue;
        float dropped = 0f;
        Vector3 before = default;
        for (int i = 0; i < 240; i++)
        {
            float left = Math.Clamp(SoldierRig.ReloadSeconds - ((i - 60) * Step), 0f, SoldierRig.ReloadSeconds);
            rig.Update(new SoldierMotion { AimPitchRadians = 0f, ReloadLeft = i < 60 ? 0f : left }, Step, static _ => 0f);
            dropped = MathF.Max(dropped, Vector3.Distance(rig.Magazine.Translation, rig.Rifle.Translation));
            TestRunner.AssertTrue(rig.GripErrors.Left < 0.005f && rig.GripErrors.Right < 0.005f, $"A hand missed by {rig.GripErrors} at step {i}.");
            TestRunner.AssertTrue(i == 0 || Vector3.Distance(before, rig.Wrists.Left) < 0.08f, $"The left hand jumped at step {i}.");
            before = rig.Wrists.Left;
            leftBest = i == 59 ? Vector3.Distance(rig.Wrists.Left, rig.Wrists.Right) : leftBest;
        }

        TestRunner.AssertTrue(characters.Models.Count > 2 && dropped > 0.15f, $"The magazine only came out {dropped} m.");
        TestRunner.AssertTrue(MathF.Abs(Vector3.Distance(rig.Wrists.Left, rig.Wrists.Right) - leftBest) < 0.01f, "The left hand comes back to where it was.");
    }
}
