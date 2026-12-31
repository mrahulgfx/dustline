using System.Numerics;
using Dustline.Engine.Animation;
using Dustline.Engine.Core;
using Dustline.Engine.Graphics.Resources;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Materials;
using Dustline.Engine.Resources.Models;
using Dustline.Game.Characters.Player;
using Dustline.Game.Characters.Soldiers;
using Dustline.Game.Combat;
using Dustline.Game.Weapons;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

internal static class CombatTests
{
    private const float Step = 1f / 60f;

    private static readonly MovementInputState Hold = MovementInputState.Zero with { Fire = true };
    private static readonly MovementInputState Click = Hold with { FirePressed = true };

    public static void Register(TestRunner runner)
    {
        runner.Run("Combat: rays find the nearest triangle from any side and across columns", RaysFindTriangles);
        runner.Run("Combat: rays meet the round body and ends of a capsule", RaysFindCapsules);
        runner.Run("Weapons: the M4A1 keeps its approved values and broken data is rejected", WeaponData);
        runner.Run("Weapons: automatic fire keeps its rate, empties the magazine and stops", RateAndAmmunition);
        runner.Run("Weapons: reloading keeps a chambered round and takes longer when dry", Reloading);
        runner.Run("Weapons: aiming and standing still shoot straighter, recoil climbs and mostly stays", SpreadAndRecoil);
        runner.Run("Weapons: sights line up with the eye", SightsLineUp);
        runner.Run("Weapons: both hands stay with the gun and nothing jumps in a reload", ReloadIsSmooth);
        runner.Run("Combat: a guard takes three body shots or one to the head, a friend none", DamageRules);
        runner.Run("Combat: a minute of shooting allocates nothing", ShootingDoesNotAllocate);
        runner.Run("Player: the view tips up and down within its limit", PitchLimit);
    }

    private static ModelPrimitivePart Wall(float z)
    {
        TexturedVertex Corner(float x, float y) => new(new Vector3(x, y, z), Vector3.UnitZ, Vector4.UnitX, Vector2.Zero, Vector4.One);
        return new ModelPrimitivePart("wall", [Corner(-9f, 0f), Corner(9f, 0f), Corner(9f, 4f), Corner(-9f, 4f)], [0, 1, 2, 0, 2, 3],
            SurfaceMaterialDefinition.CreateDefault(), default);
    }

    private static void RaysFindTriangles()
    {
        var scene = new RaycastScene();
        scene.Add(Wall(-30f), Matrix4x4.Identity, 1);
        scene.Add(Wall(-7f), Matrix4x4.Identity, 2);
        TestRunner.AssertTrue(scene.TryRaycast(new Vector3(0.3f, 1f, 0f), -Vector3.UnitZ, 100f, out RayHit hit) && hit.Surface == 2, "The nearer wall must win.");
        TestRunner.AssertNear(hit.Distance, 7f, 1e-4f, "Distance");
        TestRunner.AssertNear(hit.Normal.Z, 1f, 1e-4f, "Normal against the ray");
        TestRunner.AssertTrue(scene.TryRaycast(new Vector3(0.3f, 1f, -50f), Vector3.UnitZ, 100f, out hit) && hit.Surface == 1 && hit.Normal.Z < 0f, "Walls have two sides.");
        Vector3 slanted = Vector3.Normalize(new Vector3(0.7f, 0.1f, -1f));
        TestRunner.AssertTrue(scene.TryRaycast(new Vector3(-4f, 1f, 0f), slanted, 100f, out hit), "A slanted ray crosses several columns.");
        TestRunner.AssertNear(hit.Distance, 7f / -slanted.Z, 1e-3f, "Slanted distance");
        TestRunner.AssertTrue(!scene.TryRaycast(new Vector3(0.3f, 1f, 0f), -Vector3.UnitZ, 6.9f, out _), "The wall is out of range.");
        TestRunner.AssertTrue(!scene.TryRaycast(new Vector3(0.3f, 1f, 0f), Vector3.UnitY, 100f, out _), "Straight up there is only sky.");
    }

    private static void RaysFindCapsules()
    {
        var rod = new Capsule(new Vector3(0f, 1f, -5f), new Vector3(0f, 2f, -5f), 0.2f);
        TestRunner.AssertNear(rod.Raycast(new Vector3(0f, 1.5f, 0f), -Vector3.UnitZ) ?? -1f, 4.8f, 1e-4f, "Middle");
        TestRunner.AssertNear(rod.Raycast(new Vector3(0f, 2.1f, 0f), -Vector3.UnitZ) ?? -1f, 5f - MathF.Sqrt(0.03f), 1e-4f, "Round end");
        TestRunner.AssertTrue(rod.Raycast(new Vector3(0f, 2.21f, 0f), -Vector3.UnitZ) is null, "Just over it");
        TestRunner.AssertTrue(rod.Raycast(new Vector3(0f, 1.5f, 0f), Vector3.UnitZ) is null, "Behind the origin");
    }

    private static WeaponDefinition LoadM4() => WeaponDefinition.Load(Path.Combine(OutpostAssets.Root, "Data", "Weapons", "m4a1.json"));

    private static void WeaponData()
    {
        WeaponDefinition m4 = LoadM4();
        TestRunner.AssertTrue(m4 is { Automatic: true, MagazineCapacity: 30, ReserveRounds: 120, Damage: 36f, HeadDamage: 100f, SecondsPerShot: 0.105f, ReloadSeconds: 1.9f },
            "The approved values of the M4A1 changed.");
        string path = Path.GetTempFileName();
        try
        {
            string good = File.ReadAllText(Path.Combine(OutpostAssets.Root, "Data", "Weapons", "m4a1.json"));
            foreach (var (from, to, field) in new[]
            {
                ("\"secondsPerShot\": 0.105", "\"secondsPerShot\": 0", "SecondsPerShot"),
                ("\"pull\": [0.1,", "\"pull\": [], \"unused\": [0.1,", "Pull"),
                ("\"modelId\": \"fp_m4a1\"", "\"modelId\": \"\"", "ModelId")
            })
            {
                File.WriteAllText(path, good.Replace(from, to));
                var error = TestRunner.AssertThrows<ConfigurationValidationException>(() => WeaponDefinition.Load(path), field);
                TestRunner.AssertTrue(error.Message.Contains(field), $"Expected the message to name {field}: {error.Message}");
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void RateAndAmmunition()
    {
        var gun = new PlayerWeapon(LoadM4());
        int shots = 0;
        for (int i = 0; i < 60; i++)
        {
            shots += gun.Update(i == 0 ? Click : Hold, Step) ? 1 : 0;
        }

        TestRunner.AssertTrue(shots is 9 or 10, $"0.105 s a shot makes 9 or 10 in a second, got {shots}.");
        TestRunner.AssertTrue(gun.Magazine == 30 - shots && gun.Reserve == 120, "Every shot takes one round.");
        while (gun.Magazine > 0)
        {
            gun.Update(Hold, Step);
        }

        for (int i = 0; i < 10; i++)
        {
            TestRunner.AssertTrue(!gun.Update(Hold, Step), "An empty gun fired.");
        }

        TestRunner.AssertTrue(gun.IsReloading && gun.IsDry, "Holding the trigger of an empty gun reloads it.");
    }

    private static float ReloadFor(PlayerWeapon gun)
    {
        gun.Update(MovementInputState.Zero with { ReloadPressed = true }, Step);
        float seconds = 0f;
        while (gun.IsReloading)
        {
            // Pulling the trigger does nothing until the reload is over.
            TestRunner.AssertTrue(!gun.Update(gun.ReloadPart < 0.95f ? Click : MovementInputState.Zero, Step), "The gun fired during a reload.");
            seconds += Step;
        }

        return seconds;
    }

    private static void Reloading()
    {
        var gun = new PlayerWeapon(LoadM4());
        gun.Update(MovementInputState.Zero with { ReloadPressed = true }, Step);
        TestRunner.AssertTrue(!gun.IsReloading, "A full gun is not reloaded.");
        gun.Update(Click, Step);
        TestRunner.AssertNear(ReloadFor(gun), 1.9f, 0.04f, "Reload with a round left");
        TestRunner.AssertTrue(gun.Magazine == 31 && gun.Reserve == 118, $"The chambered round stays: {gun.Magazine} and {gun.Reserve}.");
        while (gun.Magazine > 0)
        {
            gun.Update(Hold, Step);
        }

        TestRunner.AssertNear(ReloadFor(gun), 1.9f * 1.35f, 0.04f, "Reload of an empty gun");
        TestRunner.AssertTrue(gun.Magazine == 30 && gun.Reserve == 88, $"An empty gun gets a magazine: {gun.Magazine} and {gun.Reserve}.");
    }

    private static void SpreadAndRecoil()
    {
        float SpreadAfter(MovementInputState input)
        {
            var gun = new PlayerWeapon(LoadM4());
            for (int i = 0; i < 90; i++)
            {
                gun.Update(input, Step);
            }

            return gun.Spread;
        }

        float still = SpreadAfter(MovementInputState.Zero);
        TestRunner.AssertTrue(SpreadAfter(MovementInputState.Zero with { Aim = true }) < 1e-4f, "Sights are exact.");
        TestRunner.AssertTrue(still > 0.004f && still < SpreadAfter(new MovementInputState(Vector2.UnitY, 0f)), "Walking spreads the shots.");

        var burst = new PlayerWeapon(LoadM4());
        float pitch = 0f;
        float highest = 0f;
        for (int i = 0; i < 180; i++)
        {
            burst.Update(i < 60 ? Hold : MovementInputState.Zero, Step);
            pitch += burst.ViewKick.Y;
            highest = MathF.Max(highest, pitch);
        }

        // The player brings the gun down again; only a little of it settles by itself.
        TestRunner.AssertTrue(highest > 0.08f && pitch > highest * 0.6f && pitch < highest * 0.85f, $"The muzzle climbed {highest} and settled at {pitch} radians.");
    }

    private static FirstPersonWeapon LoadView(out PlayerWeapon gun)
    {
        gun = new PlayerWeapon(LoadM4());
        return new FirstPersonWeapon(View.Value, gun.Definition, 0);
    }

    internal static readonly Lazy<LoadedModelAsset> View = new(() =>
        GlbModelLoader.LoadFromFile(Path.Combine(OutpostAssets.Root, "Models", "Weapons", "fp_m4a1.glb"), "fp_m4a1"));

    private static void SightsLineUp()
    {
        FirstPersonWeapon view = LoadView(out PlayerWeapon gun);
        for (int i = 0; i < 120; i++)
        {
            gun.Update(MovementInputState.Zero with { Aim = true }, Step);
            view.Update(gun, Step, Matrix4x4.Identity);
        }

        // The model marks the point behind its rear sight that the eye looks through.
        Vector3 sight = view.GunFromEye.Apply(View.Value.Skeleton!.Rest[View.Value.Skeleton.Find("AimPoint")].Translation);
        TestRunner.AssertTrue(MathF.Abs(sight.X) < 0.003f && MathF.Abs(sight.Y) < 0.003f && sight.Z < 0f, $"The sight is at {sight} seen from the eye.");
        Vector3 barrel = Vector3.Transform(-Vector3.UnitZ, view.GunFromEye.Rotation);
        TestRunner.AssertTrue(Vector3.Dot(barrel, -Vector3.UnitZ) > 0.9999f, "The barrel must lie along the view.");
    }

    private static void ReloadIsSmooth()
    {
        foreach (bool dry in new[] { false, true })
        {
            FirstPersonWeapon view = LoadView(out PlayerWeapon gun);
            for (int i = 0; dry ? gun.Magazine > 0 : i < 20; i++)
            {
                gun.Update(Hold, Step);
                view.Update(gun, Step, Matrix4x4.Identity);
            }

            Matrix4x4[]? arms = null;
            for (int i = 0; i < 220; i++)
            {
                gun.Update(i == 40 ? MovementInputState.Zero with { ReloadPressed = true } : MovementInputState.Zero, Step);
                view.Update(gun, Step, Matrix4x4.Identity);
                (float left, float right) = view.GripErrors;
                TestRunner.AssertTrue(left < 0.001f && right < 0.001f, $"A hand missed its hold by {MathF.Max(left, right)} m at step {i}.");
                Matrix4x4[] now = [.. view.Models[0].Matrices];
                if (arms is not null && i > 5)
                {
                    int hand = Array.IndexOf(View.Value.Skeleton!.Joints, View.Value.Skeleton.Find("Hand_L"));
                    _ = Matrix4x4.Invert(View.Value.Skeleton.InverseBinds[hand], out Matrix4x4 bind);
                    float moved = Vector3.Distance(Vector3.Transform(bind.Translation, now[hand]), Vector3.Transform(bind.Translation, arms[hand]));
                    TestRunner.AssertTrue(moved < 0.09f, $"The left hand jumped {moved} m at step {i}.");
                }

                arms = now;
            }

            TestRunner.AssertTrue(!gun.IsReloading, "The reload must have ended.");
        }
    }

    private static (OutpostSession Session, PlayerCombat Combat, Soldier Friend, Soldier Guard) NewFight()
    {
        OutpostCharacters characters = SoldierTests.Characters.Value;
        // Fresh soldiers: the shared ones must stay alive for the other tests.
        var placement = SoldierPlacement.Load(Path.Combine(OutpostAssets.Root, "Maps", "Outpost07", "characters.json"));
        var clips = MovementClips.Load(Path.Combine(OutpostAssets.Root, "Animations", "soldier_moves.bin"));
        var grip = WeaponGrip.Load(Path.Combine(OutpostAssets.Root, "Data", "Weapons", "m4a1-grip.json"));
        Soldier[] soldiers = [.. placement.Soldiers.Take(2).Select(entry =>
        {
            int model = characters.Models.FindIndex(model => model.AssetPath == entry.ModelId);
            Skeleton skeleton = characters.Models[model].Skeleton!;
            return new Soldier(new SoldierRig(skeleton, characters.Models[0].Skeleton!, grip, clips), skeleton, model, 0, entry);
        })];
        var targets = new ShotTargets(soldiers);
        var gun = new PlayerWeapon(LoadM4());
        var combat = new PlayerCombat(gun, new FirstPersonWeapon(View.Value, gun.Definition, 0), new ShellCasings(0), targets);
        var session = new OutpostSession(OutpostAssets.LoadLevel(), soldiers: soldiers, combat: combat);
        targets.AddScenery(session.Level.StaticGeometry[0]);
        return (session, combat, soldiers.Single(soldier => !soldier.IsHostile), soldiers.Single(soldier => soldier.IsHostile));
    }

    private static void DamageRules()
    {
        (OutpostSession session, PlayerCombat combat, Soldier friend, Soldier guard) = NewFight();
        void ShootAt(Soldier soldier, float height)
        {
            for (int i = 0; i < 40; i++)
            {
                Vector3 eye = session.BuildRenderFrame().Camera.WorldPosition;
                Vector3 to = new Vector3(soldier.Position.X, session.CollisionWorld.GroundHeight(soldier.Position) + height, soldier.Position.Y) - eye;
                session.Player.Turn(MathF.IEEERemainder(MathF.Atan2(to.X, -to.Z) - session.Player.YawRadians, MathF.Tau),
                    MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length()) - session.Player.PitchRadians);
                session.StepSimulation(i == 39 ? Click with { Aim = true } : MovementInputState.Zero with { Aim = true }, Step);
            }
        }

        ShootAt(friend, 1.2f);
        TestRunner.AssertTrue(friend.Health == 100f, "A friend was hurt.");
        ShootAt(guard, 1.2f);
        TestRunner.AssertTrue(guard.Health == 64f && combat.LastHit?.Soldier == guard, $"One body shot leaves 64 of 100, got {guard.Health}.");
        ShootAt(guard, 1.2f);
        ShootAt(guard, 1.2f);
        TestRunner.AssertTrue(!guard.IsAlive, "Three body shots are fatal.");
        Vector2 place = guard.Position;
        for (int i = 0; i < 300; i++)
        {
            session.StepSimulation(MovementInputState.Zero, Step);
        }

        TestRunner.AssertTrue(guard.Position == place, "The dead stay where they fell.");
        ShootAt(guard, 0.3f);
        TestRunner.AssertTrue(combat.LastHit?.Soldier is null, "The dead are not hit again.");

        TestRunner.AssertTrue(guard.TakeHit(500f, isHead: true, Vector3.Zero, session.CollisionWorld) is false, "Nobody dies twice.");
        (OutpostSession second, _, _, Soldier other) = NewFight();
        TestRunner.AssertTrue(other.TakeHit(100f, isHead: true, new Vector3(0f, 1.6f, 26f), second.CollisionWorld), "One shot to the head is fatal.");
    }

    private static void ShootingDoesNotAllocate()
    {
        (OutpostSession session, PlayerCombat combat, _, _) = NewFight();
        // The first seconds also load code that has not run before, such as a guard's search for a way.
        for (int i = 0; i < 600; i++)
        {
            session.StepSimulation(Hold, Step);
            session.Health.Reset();
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 3600; i++)
        {
            session.StepSimulation(Hold with { MoveAxes = new Vector2(MathF.Sin(i * 0.05f), 0f), PitchDeltaRadians = -0.004f, Aim = i % 200 > 100 }, Step);
            _ = session.BuildRenderFrame();
            // The guard shoots back; starting over would be a new gun, not a step.
            session.Health.Reset();
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        TestRunner.AssertTrue(combat.Weapon.Magazine == 0 && combat.Weapon.Reserve == 0, "The minute was meant to use up all rounds.");
        TestRunner.AssertTrue(allocated == 0, $"A minute of shooting allocated {allocated} bytes.");
    }

    private static void PitchLimit()
    {
        var player = new PlayerController(PlayerMovementSettings.Default);
        var world = new CollisionWorld([]);
        player.Update(MovementInputState.Zero with { PitchDeltaRadians = 0.4f }, Step, world);
        TestRunner.AssertNear(player.PitchRadians, 0.4f, 1e-6f, "Looking up");
        player.Update(MovementInputState.Zero with { PitchDeltaRadians = -9f }, Step, world);
        TestRunner.AssertNear(player.PitchRadians, -1.25f, 1e-6f, "Limit");
    }
}
