using System.Numerics;
using Dustline.Engine.Input;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Models;
using Dustline.Game.Audio;
using Dustline.Game.Characters.Player;
using Dustline.Game.Combat;
using Dustline.Game.Platform;
using Dustline.Game.Weapons;
using Dustline.Game.World;
using static Dustline.Tests.TestRunner;

namespace Dustline.Tests.Engine;

/// <summary>Every gun of the rack goes through what the carbine has to do, and through what only it does.</summary>
internal static class ArsenalTests
{
    private const float Step = 1f / 60f;
    private static readonly MovementInputState Rest = MovementInputState.Zero;
    private static readonly MovementInputState Click = Rest with { Fire = true, FirePressed = true };
    private static readonly MovementInputState Reload = Rest with { ReloadPressed = true };

    private static string Folder => Path.Combine(OutpostAssets.Root, "Data", "Weapons");

    private static readonly Lazy<(string Id, WeaponDefinition Gun, LoadedModelAsset Model)[]> Rack = new(() =>
    [
        .. WeaponRack.Load(Path.Combine(Folder, "rack.json")).Guns.AsParallel().AsOrdered().Select(id =>
        {
            WeaponDefinition gun = WeaponDefinition.Load(Path.Combine(Folder, id + ".json"));
            return (id, gun, GlbModelLoader.LoadFromFile(Path.Combine(OutpostAssets.Root, "Models", "Weapons", gun.ModelId + ".glb"), gun.ModelId));
        })
    ]);

    public static void Register(TestRunner runner)
    {
        runner.Run("Guns: the six guns have their approved names and numbers", NumbersAreApproved);
        runner.Run("Guns: each kicks after its own kind, stays up, and shoots as straight as before", KicksAfterItsKind);
        runner.Run("Guns: every gun's sights line up with the eye", SightsLineUp);
        runner.Run("Guns: the fingers close round the front of the pistol's grip", PistolIsGripped);
        runner.Run("Guns: the left hand carries the shotgun and closes round its fore-end", ShotgunIsHeld);
        runner.Run("Guns: in every reload the hands stay with the gun, nothing jumps, and the rounds add up", ReloadsAreSmooth);
        runner.Run("Guns: every moving part and every sound of every gun is there", NothingIsMissing);
        runner.Run("Guns: shells go in one by one, and a shot interrupts it", ShellsGoInOneByOne);
        runner.Run("Guns: reloads sound like their gun", ReloadsSoundRight);
        runner.Run("Guns: pellets spread, count as one hit and weaken with distance", PelletsWork);
        runner.Run("Guns: keys and wheel change guns, each keeps its rounds, and none fires on the way", SwitchingWorks);
        runner.Run("Guns: the telescope hides the gun and shoots straight", TelescopeWorks);
    }

    private static void NumbersAreApproved()
    {
        (string, string, int, float, float, float, float, int)[] approved =
        [
            ("m4a1", "LANNER", 30, 0.105f, 36f, 1.9f, 55f, 120), ("eagle", "MERLIN", 7, 0.34f, 78f, 1.9f, 65f, 28), ("mp5", "SHIKRA", 30, 0.078f, 27f, 1.75f, 9f, 90),
            ("m110", "ALTAI", 20, 0.3f, 96f, 2.1f, 24f, 40), ("m1014", "BUZZARD", 7, 0.26f, 19f, 0.62f, 60f, 28),
            ("saker", "SAKER", 5, 0.92f, 125f, 2.4f, 22f, 20)
        ];
        AssertTrue(Rack.Value.Select(entry => (entry.Id, entry.Gun.Label, entry.Gun.MagazineCapacity, entry.Gun.SecondsPerShot, entry.Gun.Damage,
            entry.Gun.ReloadSeconds, entry.Gun.NoiseMeters, entry.Gun.ReserveRounds)).SequenceEqual(approved), "A gun differs from its approved numbers.");
    }

    private static void KicksAfterItsKind()
    {
        // One shot from the hip: the highest the view goes, and where it is a second later, in degrees.
        (float Most, float Stays, float Stray) Shot(string id)
        {
            var gun = new PlayerWeapon(Rack.Value.First(entry => entry.Id == id).Gun);
            float stray = gun.Spread;
            float pitch = 0f;
            float most = 0f;
            for (int i = 0; i < 60; i++)
            {
                gun.Update(i == 0 ? Click : Rest, Step);
                pitch += float.RadiansToDegrees(gun.ViewKick.Y);
                most = MathF.Max(most, pitch);
            }

            return (most, pitch, stray);
        }

        // The heavy pistol kicks harder but keeps the previous accuracy.
        (float most, float stays, float straight) = Shot("eagle");
        AssertNear(most, 1.67f, 0.1f, "Kick of the pistol in degrees");
        AssertNear(stays, 1.17f, 0.1f, "What stays of it");
        AssertNear(straight, 0.005f, 1e-5f, "A harder kick must not make the pistol less exact");
        string[] byWeight = ["mp5", "m4a1", "eagle", "m1014"];
        AssertTrue(byWeight.Zip(byWeight.Skip(1)).All(pair => Shot(pair.First).Most < Shot(pair.Second).Most * 0.8f), "Each has to kick clearly harder than the one before.");
    }

    private static void SightsLineUp()
    {
        foreach (var (id, gun, model) in Rack.Value)
        {
            var weapon = new PlayerWeapon(gun);
            var view = new FirstPersonWeapon(model, gun, 0);
            for (int i = 0; i < 150; i++)
            {
                weapon.Update(Rest with { Aim = true }, Step);
                view.Update(weapon, Step, Matrix4x4.Identity);
            }

            Vector3 sight = view.GunFromEye.Apply(model.Skeleton!.Rest[model.Skeleton.Find("AimPoint")].Translation);
            AssertTrue(MathF.Abs(sight.X) < 0.004f && MathF.Abs(sight.Y) < 0.004f && sight.Z < 0f, $"{id}: the sight is at {sight} seen from the eye.");
            Vector3 barrel = Vector3.Transform(-Vector3.UnitZ, view.GunFromEye.Rotation);
            AssertTrue(Vector3.Dot(barrel, -Vector3.UnitZ) > 0.9999f, $"{id}: the barrel does not lie along the view.");
        }
    }

    private static void PistolIsGripped()
    {
        (_, WeaponDefinition gun, LoadedModelAsset model) = Rack.Value.First(entry => entry.Id == "eagle");
        var view = new FirstPersonWeapon(model, gun, 0);
        view.Update(new PlayerWeapon(gun), Step, Matrix4x4.Identity);
        // The last bones of the middle, ring and little finger lie in front of the grip or on its far side.
        foreach (string bone in new[] { "Bone_R.011", "Bone_R.015", "Bone_R.019" })
        {
            int joint = Array.IndexOf(model.Skeleton!.Joints, model.Skeleton.Find(bone));
            _ = Matrix4x4.Invert(model.Skeleton.InverseBinds[joint], out Matrix4x4 bind);
            _ = Matrix4x4.Invert(view.Models[1].Matrices[0], out Matrix4x4 toGun);
            Vector3 at = Vector3.Transform(Vector3.Transform(bind.Translation, view.Models[0].Matrices[joint]), toGun);
            AssertTrue(at.X < -0.02f && at.Z < 0.1f, $"{bone} is at {at} and does not reach round the grip.");
        }
    }

    private static void ShotgunIsHeld()
    {
        (_, WeaponDefinition gun, LoadedModelAsset model) = Rack.Value.First(entry => entry.Id == "m1014");
        var view = new FirstPersonWeapon(model, gun, 0);
        view.Update(new PlayerWeapon(gun), Step, Matrix4x4.Identity);
        _ = Matrix4x4.Invert(view.Models[1].Matrices[0], out Matrix4x4 toGun);
        Vector3 At(string bone)
        {
            int joint = Array.IndexOf(model.Skeleton!.Joints, model.Skeleton.Find(bone));
            _ = Matrix4x4.Invert(model.Skeleton.InverseBinds[joint], out Matrix4x4 bind);
            return Vector3.Transform(Vector3.Transform(bind.Translation, view.Models[0].Matrices[joint]), toGun);
        }

        // The fore-end is 0.106 units wide and its underside lies at 0.043: the fingers go under it and up its far side.
        foreach (string finger in new[] { "009", "013", "017" })
        {
            AssertTrue(At("Bone_L." + finger).Y > 0.01f, $"The palm hangs {(0.043f - At("Bone_L." + finger).Y) * 480f:F0} mm below the fore-end.");
        }

        foreach (string tip in new[] { "011", "015", "019" })
        {
            Vector3 at = At("Bone_L." + tip);
            AssertTrue(at.X is > 0.045f and < 0.095f && at.Y > 0.05f, $"Bone_L.{tip} is at {at} and does not close round the fore-end.");
        }
    }

    private static void ReloadsAreSmooth()
    {
        foreach (var (id, gun, model) in Rack.Value)
        {
            int hand = Array.IndexOf(model.Skeleton!.Joints, model.Skeleton.Find("Hand_L"));
            _ = Matrix4x4.Invert(model.Skeleton.InverseBinds[hand], out Matrix4x4 bind);
            foreach (bool isDry in new[] { false, true })
            {
                var weapon = new PlayerWeapon(gun);
                var view = new FirstPersonWeapon(model, gun, 0);
                int left = isDry ? 0 : gun.MagazineCapacity - 2;
                while (weapon.Magazine > left)
                {
                    weapon.Update(Click, Step);
                    view.Update(weapon, Step, Matrix4x4.Identity);
                }

                // Long enough for the recoil to settle before anything is measured.
                for (int i = 0; i < 90; i++)
                {
                    weapon.Update(Rest, Step);
                    view.Update(weapon, Step, Matrix4x4.Identity);
                }

                Vector3 At() => Vector3.Transform(bind.Translation, view.Models[0].Matrices[hand]);
                (Vector3 home, Vector3 before) = (At(), At());
                float farthest = 0f;
                weapon.Update(Reload, Step);
                AssertTrue(weapon.IsReloading, $"{id} does not reload.");
                int steps = 0;
                for (int settle = 0; settle < 60; steps++)
                {
                    settle += weapon.IsReloading ? 0 : 1;
                    weapon.Update(Rest, Step);
                    view.Update(weapon, Step, Matrix4x4.Identity);
                    (float errorLeft, float errorRight) = view.GripErrors;
                    AssertTrue(MathF.Max(errorLeft, errorRight) < 0.001f, $"{id}, dry {isDry}: a hand missed its hold by {MathF.Max(errorLeft, errorRight)} m at step {steps}.");
                    float moved = Vector3.Distance(At(), before);
                    AssertTrue(float.IsFinite(moved) && moved < 0.095f, $"{id}, dry {isDry}: the left hand jumped {moved} m at step {steps}.");
                    farthest = MathF.Max(farthest, Vector3.Distance(At(), home));
                    before = At();
                    AssertTrue(steps < 60 * 20, $"{id} never finishes its reload.");
                }

                AssertTrue(farthest > 0.1f, $"{id}: the left hand never left the gun.");
                AssertTrue(Vector3.Distance(At(), home) < 0.01f, $"{id}, dry {isDry}: the left hand ended {Vector3.Distance(At(), home)} m from where it was.");
                int chambered = isDry || gun.Feed == WeaponFeed.Shells ? 0 : 1;
                int loaded = gun.MagazineCapacity + chambered;
                AssertTrue(weapon.Magazine == loaded && weapon.Reserve == gun.ReserveRounds - (loaded - left), $"{id}, dry {isDry}: {weapon.Magazine} rounds and {weapon.Reserve} left.");
            }
        }
    }

    private static void NothingIsMissing()
    {
        foreach (var (id, gun, model) in Rack.Value)
        {
            IReadOnlyList<LoadedModelAsset> parts = FirstPersonWeapon.SplitModel(model);
            AssertTrue(parts.Count == 4 && parts.All(part => part.LodLevels[0].Parts.Count > 0), $"{id}: arms, body, bolt or magazine is empty.");
            string[] sounds = gun.Feed switch
            {
                WeaponFeed.Pistol => ["mag_release", "clip_out", "clip_in", "slide_home"],
                WeaponFeed.Shells => [.. Takes.ShellIn, "shell_bolt"],
                WeaponFeed.Belt => ["mag_release", "mag_out", "belt", "cover"],
                _ => ["mag_release", "mag_out", "mag_in", "bolt", "bolt_pull"]
            };
            foreach (string sound in sounds.Concat(new PlayerWeapon(gun).ShotSounds).Append("draw"))
            {
                AssertTrue(File.Exists(Path.Combine(OutpostAssets.Root, "Audio", sound + ".ogg")), $"{id}: {sound} is missing.");
            }
        }
    }

    private static PlayerWeapon Empty(string id, SoundCues? sounds = null)
    {
        var weapon = new PlayerWeapon(Rack.Value.First(entry => entry.Id == id).Gun);
        while (weapon.Magazine > 0)
        {
            weapon.Update(Click, Step);
        }

        for (int i = 0; i < 60; i++)
        {
            weapon.Update(Rest, Step);
        }

        weapon.Sounds = sounds;
        return weapon;
    }

    private static void ShellsGoInOneByOne()
    {
        PlayerWeapon gun = Empty("m1014");
        gun.Update(Reload, Step);
        var seen = new List<int>();
        for (int i = 0; gun.IsReloading && gun.Magazine < 3; i++)
        {
            gun.Update(Rest, Step);
            if (seen.Count == 0 || seen[^1] != gun.Magazine)
            {
                seen.Add(gun.Magazine);
            }
        }

        AssertTrue(seen.SequenceEqual([0, 1, 2, 3]) && gun.IsReloading, "Shells have to go in one at a time.");
        AssertTrue(gun.Update(Click, Step) && !gun.IsReloading && gun.Magazine == 2, "A shot has to interrupt the loading.");
    }

    private static void ReloadsSoundRight()
    {
        string[] Heard(string id, int steps)
        {
            var sounds = new SoundCues();
            PlayerWeapon gun = Empty(id, sounds);
            gun.Update(Reload, Step);
            for (int i = 0; i < steps && gun.IsReloading; i++)
            {
                gun.Update(Rest, Step);
            }

            return [.. sounds.Pending.Select(cue => cue.Name.TrimEnd('0', '1', '2', '3'))];
        }

        AssertTrue(Heard("eagle", 600).SequenceEqual(["mag_release", "clip_out", "clip_in", "slide_home"]), "A pistol sounds wrong.");
        AssertTrue(Heard("mp5", 600).SequenceEqual(["mag_release", "mag_out", "mag_in", "bolt_pull", "bolt"]), "The bolt of the SHIKRA is pulled by hand.");
        AssertTrue(Heard("m110", 600).SequenceEqual(["mag_release", "mag_out", "mag_in", "bolt"]), "The ALTAI has a catch to slap.");
        AssertTrue(Heard("m1014", 78).SequenceEqual(["shell_in", "shell_bolt", "shell_in"]), $"Shells sound wrong: {string.Join(", ", Heard("m1014", 78))}");
        // These recordings take about 80 ms to reach the contact, one tick longer than a magazine.
        AssertTrue(!Heard("eagle", 109).Contains("slide_home") && Heard("eagle", 110).Contains("slide_home"),
            "MERLIN slide cue must start on reload tick 110.");
        AssertTrue(!Heard("m1014", 35).Contains("shell_bolt") && Heard("m1014", 36).Contains("shell_bolt"),
            "BUZZARD bolt cue must start on reload tick 36.");
    }

    private static readonly Lazy<PlayerCombat> Whole = new(() => PlayerCombat.LoadRack(OutpostAssets.Root, [], new ShotTargets([])));

    private static void Take(PlayerCombat combat, int number, PlayerController player, CollisionWorld world)
    {
        combat.Update(Rest with { WeaponNumber = number }, Step, player, world, 0.425f);
        for (int i = 0; i < 60; i++)
        {
            combat.Update(Rest, Step, player, world, 0.425f);
        }
    }

    private static void SwitchingWorks()
    {
        PlayerCombat combat = Whole.Value;
        var world = new CollisionWorld([]);
        var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
        combat.Equip(hasWholeRack: false);
        combat.Reset();
        string[] Round(int steps)
        {
            var labels = new List<string>();
            for (int i = 0; i < 4; i++)
            {
                combat.Update(Rest with { WeaponSteps = steps }, Step, player, world, 0.425f);
                for (int j = 0; j < 40; j++)
                {
                    combat.Update(Rest, Step, player, world, 0.425f);
                }

                labels.Add(combat.Weapon.Definition.Label);
            }

            return [.. labels];
        }

        AssertTrue(Round(1).SequenceEqual(["MERLIN", "LANNER", "MERLIN", "LANNER"]), "In a mission the wheel goes round what the player carries.");
        Take(combat, 1, player, world);
        combat.Update(Rest with { WeaponNumber = 5 }, Step, player, world, 0.425f);
        AssertTrue(!combat.IsSwitching && combat.Slot == 0, "A gun the player does not have cannot be taken.");

        combat.Equip(hasWholeRack: true);
        combat.Reset();
        AssertTrue(Round(-1).SequenceEqual(["SAKER", "BUZZARD", "ALTAI", "SHIKRA"]), "Backwards through the whole rack.");
        Take(combat, 1, player, world);
        combat.Update(Click, Step, player, world, 0.425f);
        AssertTrue(combat.Weapon.Magazine == 29, "The carbine fires.");
        IReadOnlyList<Dustline.Engine.Rendering.DynamicModel> shown = combat.Models;

        // Holding the trigger while changing: nothing may fire before the new gun is up.
        combat.Update(Click with { WeaponNumber = 3 }, Step, player, world, 0.425f);
        int steps = 1;
        for (; combat.Slot == 0 || combat.Weapon.Magazine == 30; steps++)
        {
            AssertTrue(combat.Slot == 2 || combat.Weapon.Magazine == 29, "The old gun fired on its way down.");
            combat.Update(Click, Step, player, world, 0.425f);
            AssertTrue(steps < 120, "The new gun never fires.");
        }

        AssertTrue(steps * Step is > 0.25f and < 0.5f, $"Changing guns took {steps * Step:F2} s.");
        AssertTrue(!ReferenceEquals(shown, combat.Models), "The other gun has to be drawn.");
        Take(combat, 1, player, world);
        AssertTrue(combat.Weapon.Magazine == 29 && combat.Weapon.Definition.Label == "LANNER", "Every gun keeps its rounds.");

        // The window's own collector: number keys, and a wheel that sends parts of a notch.
        var input = new WinFormsInputCollector(new Dustline.Game.Configuration.InputConfig());
        input.OnKeyDown(Keys.D5);
        input.OnMouseWheel(-60);
        MovementInputState first = input.ConsumeStepInput();
        input.OnMouseWheel(-60);
        AssertTrue(first is { WeaponNumber: 5, WeaponSteps: 0 } && input.ConsumeStepInput() is { WeaponNumber: 0, WeaponSteps: 1 }, "Keys or wheel are read wrongly.");
    }

    private static void PelletsWork()
    {
        PlayerWeapon gun = new(Rack.Value.First(entry => entry.Id == "m1014").Gun);
        float widest = Enumerable.Range(0, 2000).Max(_ => MathF.Acos(Vector3.Dot(gun.Scatter(-Vector3.UnitZ), -Vector3.UnitZ)));
        AssertTrue(widest is > 0.03f and < 0.035f, $"Pellets spread {widest} radians.");

        // One shot at a guard from close by, and one from far away.
        float HealthAfter(float distance)
        {
            OutpostSession session = GuardTests.NewScene([new Vector2(0f, -distance)], 180f);
            var targets = session.Combat!.Targets;
            PlayerCombat combat = PlayerCombat.Load(OutpostAssets.Root, "m1014", [], targets);
            var player = new PlayerController(PlayerMovementSettings.Default, Vector2.Zero);
            for (int i = 0; i < 90; i++)
            {
                combat.Update(Rest with { Aim = true, PitchDeltaRadians = i == 0 ? -0.35f / distance : 0f }, Step, player, session.CollisionWorld, 0.425f);
            }

            combat.Update(Click with { Aim = true }, Step, player, session.CollisionWorld, 0.425f);
            AssertTrue(combat.ShotsFired == 1 && combat.ShotsHit == 1, $"At {distance} m one shot should be one hit, got {combat.ShotsHit}.");
            return session.Soldiers[0].Health;
        }

        AssertTrue(HealthAfter(4f) == 0f, "From four meters a shotgun kills.");
        AssertTrue(HealthAfter(28f) is > 40f and < 100f, "From far away it only hurts.");
    }

    private static void TelescopeWorks()
    {
        PlayerCombat combat = Whole.Value;
        combat.Equip(hasWholeRack: true);
        OutpostSession session = new(OutpostAssets.LoadLevel(), combat: combat);
        session.StartWaves(Dustline.Game.Configuration.Difficulty.Normal);
        combat.Equip(hasWholeRack: true);
        CheckScope(4, 0.21f);
        CheckScope(6, 0.13f);

        void CheckScope(int key, float maximumAngle)
        {
            session.StepSimulation(Rest with { WeaponNumber = key }, Step);
            for (int i = 0; i < 40; i++)
            {
                session.StepSimulation(Rest, Step);
            }

            int withGun = session.BuildRenderFrame().DynamicModels!.Length;
            AssertTrue(combat.Weapon.Spread > 0.02f, "From the hip a telescope is no help.");
            for (int i = 0; i < 60; i++)
            {
                session.StepSimulation(Rest with { Aim = true }, Step);
            }

            AssertTrue(combat.Weapon.IsScoped && combat.Weapon.Spread < 0.0001f, "Through the telescope it shoots straight.");
            AssertTrue(session.BuildRenderFrame().DynamicModels!.Length == withGun - 4, "Arms and gun are out of the picture.");
            AssertTrue(combat.GunFieldOfViewRadians < maximumAngle, "The telescope brings things closer.");
            AssertTrue(combat.Slot == key - 1 && combat.Weapon.Definition.IsQuiet, "A scoped rifle must be suppressed.");
        }
    }
}
