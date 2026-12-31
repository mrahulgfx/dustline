using System.Numerics;
using Dustline.Editor;
using Dustline.Engine.Animation;
using Dustline.Engine.Core;
using Dustline.Game.Characters.Hands;
using Dustline.Game.Characters.Player;
using Dustline.Game.Characters.Soldiers;
using Dustline.Game.Combat;
using Dustline.Game.Platform;
using Dustline.Game.Weapons;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

/// <summary>Checks that the editor shows and saves what it should, and that the live version comes back to the same place.</summary>
internal static class EditorTests
{
    public static void Register(TestRunner runner)
    {
        runner.Run("Saving changes only the numbers that were changed", SavingKeepsTheRest);
        runner.Run("Numbers the game would refuse are not saved", BadNumbersAreRefused);
        runner.Run("A moved palm moves the hand by as much, for players and soldiers", OffsetsMoveHands);
        runner.Run("Everything the editor shows keeps both hands on the gun", BenchesAreSound);
        runner.Run("The live version comes back to where the player was", LiveKeepsThePlace);
    }

    private static string Weapons => Path.Combine(OutpostAssets.Root, "Data", "Weapons");

    private static HoldFile<WeaponGrip> Open(string path) => new(path, WeaponGrip.Load, static grip =>
    [
        new Hold("right hand", "right", grip.Right, "rightOffset", grip.RightOffset),
        new Hold("left hand", "left", grip.Left, "leftOffset", grip.LeftOffset),
        new Hold("left on magazine", "magazine", grip.Magazine, "magazineOffset", grip.MagazineOffset)
    ]);

    private static void InFolder(Action<string> test)
    {
        string folder = Directory.CreateTempSubdirectory("dustline-editor-test").FullName;
        try
        {
            test(folder);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void SavingKeepsTheRest() => InFolder(folder =>
    {
        string path = Path.Combine(folder, "grip.json");
        string backups = Path.Combine(folder, "backups");
        File.Copy(Path.Combine(Weapons, "m4a1-grip.json"), path);
        string before = File.ReadAllText(path);
        HoldFile<WeaponGrip> file = Open(path);
        file.Save(backups);
        TestRunner.AssertTrue(File.ReadAllText(path) == before && !Directory.Exists(backups), "Without a change nothing is written.");

        file.Edited.Right[1][2] += 7f;
        file.Edited.LeftOffset[1] = -3.5f;
        file.Edited.LeftOffset[5] = 12f;
        file.Save(backups);
        WeaponGrip saved = WeaponGrip.Load(path);
        TestRunner.AssertTrue(saved.Right[1][2] == file.Edited.Right[1][2] && saved.LeftOffset.SequenceEqual(new[] { 0f, -3.5f, 0f, 0f, 0f, 12f }), "The changes are in the file.");
        TestRunner.AssertTrue(saved.Magazine.SelectMany(finger => finger).SequenceEqual(file.Saved.Magazine.SelectMany(finger => finger)), "Other hands stay.");
        string[] old = before.Split('\n');
        string[] now = File.ReadAllText(path).Split('\n');
        TestRunner.AssertTrue(now.Length == old.Length + 1 && old.Except(now).Count() == 1, "Only one line changed and one is new; comments stay.");
        TestRunner.AssertTrue(File.ReadAllText(Directory.GetFiles(backups).Single()) == before, "The old file is kept.");

        file.Edited.LeftOffset[1] = 4f;
        file.Save(backups);
        TestRunner.AssertTrue(File.ReadAllText(path).Split("leftOffset").Length == 2, "A second save replaces the line.");
        file.Edited.LeftOffset[1] = 99f;
        file.Undo();
        TestRunner.AssertTrue(file.Edited.LeftOffset[1] == 4f, "Undo goes back to what was saved.");

        // The player's gun has the same hands under other names.
        string gun = Path.Combine(folder, "gun.json");
        File.Copy(Path.Combine(Weapons, "m4a1.json"), gun);
        var weapon = new HoldFile<WeaponDefinition>(gun, WeaponDefinition.Load, static g =>
            [new Hold("right hand", "rightFingers", g.RightFingers, "rightOffset", g.RightOffset)]);
        weapon.Edited.RightOffset[0] = 2f;
        weapon.Save(backups);
        TestRunner.AssertTrue(WeaponDefinition.Load(gun) is { SecondsPerShot: 0.105f } after && after.RightOffset[0] == 2f, "The gun's file takes it too.");
    });

    private static void BadNumbersAreRefused() => InFolder(folder =>
    {
        string path = Path.Combine(folder, "grip.json");
        File.Copy(Path.Combine(Weapons, "m4a1-grip.json"), path);
        string before = File.ReadAllText(path);
        HoldFile<WeaponGrip> file = Open(path);
        file.Edited.Left[0][0] = 500f;
        TestRunner.AssertThrows<ConfigurationValidationException>(() => file.Save(Path.Combine(folder, "backups")), "500 degrees");
        TestRunner.AssertTrue(File.ReadAllText(path) == before && !File.Exists(path + ".new"), "The file is as it was.");
        TestRunner.AssertTrue(!PalmOffset.IsValid([0f, 0f, 0f]) && !PalmOffset.IsValid([500f, 0f, 0f, 0f, 0f, 0f]), "Offsets have limits.");
    });

    private static void OffsetsMoveHands()
    {
        OutpostCharacters characters = SoldierTests.Characters.Value;
        Skeleton skeleton = characters.Models[2].Skeleton!;
        var clips = MovementClips.Load(Path.Combine(OutpostAssets.Root, "Animations", "soldier_moves.bin"));
        Vector3 WristOnRifle(WeaponGrip grip)
        {
            var rig = new SoldierRig(skeleton, characters.Models[0].Skeleton!, grip, clips);
            for (int i = 0; i < 60; i++)
            {
                rig.Update(new SoldierMotion { AimPitchRadians = 0f }, 1f / 60f, static _ => 0f);
            }

            return Vector3.Transform(rig.Wrists.Left - rig.Rifle.Translation, Quaternion.Inverse(rig.Rifle.Rotation));
        }

        string path = Path.Combine(Weapons, "m4a1-grip.json");
        WeaponGrip moved = WeaponGrip.Load(path);
        Vector3 before = WristOnRifle(moved);
        moved.LeftOffset[2] += 20f;
        Vector3 by = WristOnRifle(moved) - before;
        TestRunner.AssertTrue((by - new Vector3(0f, 0f, 0.02f)).Length() < 0.001f, $"20 mm along the barrel moved the soldier's hand by {by}.");

        WeaponDefinition gun = WeaponDefinition.Load(Path.Combine(Weapons, "m4a1.json"));
        HandBench bench = NewHands(() => gun);
        bench.GoTo(20);
        Vector3 wrist = bench.Arm(isLeft: true).Wrist;
        gun.LeftOffset[1] += 10f;
        bench.GoTo(20);
        TestRunner.AssertNear(Vector3.Distance(wrist, bench.Arm(isLeft: true).Wrist), 0.01f, 0.0005f, "10 mm on the player's gun");
    }

    private static HandBench NewHands(Func<WeaponDefinition> gun) => new(CombatTests.View.Value, 0, new ShellCasings(4), gun);

    private static void BenchesAreSound()
    {
        WeaponDefinition gun = WeaponDefinition.Load(Path.Combine(Weapons, "m4a1.json"));
        HandBench hands = NewHands(() => gun);
        for (int action = 0; action < HandBench.Actions.Length; action++)
        {
            hands.Action = action;
            Check(hands, HandBench.Actions[action], 0.001f);
        }

        OutpostCharacters characters = SoldierTests.Characters.Value;
        WeaponGrip grip = WeaponGrip.Load(Path.Combine(Weapons, "m4a1-grip.json"));
        var people = new PersonBench([(2, characters.Models[2].Skeleton!)], characters.Models[0].Skeleton!,
            MovementClips.Load(Path.Combine(OutpostAssets.Root, "Animations", "soldier_moves.bin")), () => grip);
        for (int doing = 0; doing < PersonBench.Doings.Length; doing++)
        {
            people.Doing = doing;
            Check(people, PersonBench.Doings[doing], 0.005f);
        }
        people.Unarmed = true;
        foreach (int doing in new[] { 0, 2, 4, 5, 6, 7 })
        {
            people.Doing = doing;
            people.GoTo(90);
            TestRunner.AssertTrue(people.Frames(1.6f).DynamicModels!.Length == 1, "Unarmed preview still draws equipment.");
        }

        static void Check(Bench bench, string name, float most)
        {
            bench.Begin();
            for (int i = 0; i < bench.Length; i++)
            {
                bench.Step();
                TestRunner.AssertTrue(bench.GripErrors.Left < most && bench.GripErrors.Right < most, $"{name}: a hand is off by {bench.GripErrors} at step {i}.");
            }

            // The same moment looks the same when it is played again.
            bench.GoTo(40);
            Vector3 first = bench.Arm(isLeft: true).Wrist;
            bench.GoTo(40);
            TestRunner.AssertTrue(Vector3.Distance(first, bench.Arm(isLeft: true).Wrist) < 1e-4f && bench.Frame == 40, $"{name} does not repeat itself.");
            TestRunner.AssertTrue(bench.Frames(1.6f).DynamicModels!.Length >= 3, $"{name} shows nothing.");
        }
    }

    private static void LiveKeepsThePlace() => InFolder(folder =>
    {
        OutpostSession Play() => new(OutpostAssets.LoadLevel());
        var live = new LiveRefresh(folder);
        OutpostSession before = Play();
        TestRunner.AssertTrue(before.Player.TryStandAt(new Vector2(0.5f, 4f), 1.2f, -0.3f, before.CollisionWorld), "There is room on the road.");
        live.NotePlace(before);
        OutpostSession after = Play();
        live.ReturnToPlace(after);
        TestRunner.AssertTrue(after.Player.Position == before.Player.Position, "The player stands at the same place.");
        TestRunner.AssertNear(after.Player.YawRadians, 1.2f, 1e-5f, "Heading");
        TestRunner.AssertNear(after.Player.PitchRadians, -0.3f, 1e-5f, "Tilt");

        OutpostSession next = Play();
        live.ReturnToPlace(next);
        TestRunner.AssertTrue(next.Player.Position == PlayerMovementSettings.Default.DefaultSpawnPosition, "A note counts once.");
        TestRunner.AssertTrue(!next.Player.TryStandAt(new Vector2(-19.5f, 5f), 0f, 0f, next.CollisionWorld), "Nobody comes back inside a wall.");
        File.WriteAllText(Path.Combine(folder, "place.json"), "{ \"X\": ");
        live.ReturnToPlace(next);

        TestRunner.AssertTrue(!live.IsAsked(1f), "Nobody has asked yet.");
        File.WriteAllText(Path.Combine(folder, "refresh"), string.Empty);
        TestRunner.AssertTrue(live.IsAsked(1f) && !live.IsAsked(1f), "One request is answered once.");
    });
}
