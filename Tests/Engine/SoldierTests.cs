using System.Numerics;
using Dustline.Engine.Animation;
using Dustline.Engine.Core;
using Dustline.Engine.Physics;
using Dustline.Engine.Resources.Models;
using Dustline.Game.Characters.Soldiers;
using Dustline.Game.World;

namespace Dustline.Tests.Engine;

internal static class SoldierTests
{
    private const float Step = 1f / 60f;

    // Decoding both characters' textures takes seconds, so all checks share them.
    internal static readonly Lazy<OutpostCharacters> Characters = new(() => OutpostCharacters.Load(OutpostAssets.Root));

    public static void Register(TestRunner runner)
    {
        runner.Run("Animation: a limb bends to a goal in reach and never stretches", LimbReach);
        runner.Run("Animation: bones compose like their matrices", BoneComposition);
        runner.Run("Soldiers: skins load with three detail levels and weights that add up", SkinsLoad);
        runner.Run("Soldiers: only hostile guards carry GOSHAWK with a separate magazine", GuardRifles);
        runner.Run("Soldiers: broken movement and placement files are rejected", BrokenFiles);
        runner.Run("Soldiers: a patrol keeps its speed, its feet planted and both hands on the rifle", PatrolIsSound);
        runner.Run("Soldiers: hands stay on the rifle and it points where they aim, in every stance", HandsStayOn);
        runner.Run("Soldiers: the stock rests in the shoulder, at ease with the muzzle down and aiming with the eye behind the sight", RifleIsShouldered);
        runner.Run("Soldiers: feet do not slide while turning and kneeling", FeetDoNotSlide);
        runner.Run("Soldiers: no joint jumps between movements", NothingSnaps);
        runner.Run("Soldiers: reeling from a hit bends them over without a jump, a loose hand or dragging feet", ReelingIsSound);
        runner.Run("Soldiers: every death ends on the ground with the rifle in the hand", DeathsEndOnTheGround);
        runner.Run("Soldiers: standing with level sights keeps the gaze level", LevelGaze);
        runner.Run("Soldiers: lowering the rifle returns to a balanced stance", BalancedStance);
        runner.Run("Unarmed: feet stay planted through turns and kneels", () => FeetDoNotSlide(NewRig(true)));
        runner.Run("Unarmed: no joint snaps through changes of pace and falling", () => NothingSnaps(NewRig(true)));
        runner.Run("Unarmed: hands clear the torso, counter the stride and allocate nothing", FreeHands);
        runner.Run("Soldiers: running keeps the gaze forward", RunGaze);
        runner.Run("Soldiers: walking and running upright, not in a crouch", LegsAreUpright);
        runner.Run("Soldiers: whoever watches the player turns the body along with the head", BodyFollowsHead);
        runner.Run("Soldiers: the head follows a target within a neck's reach", HeadFollows);
    }

    private static void LimbReach()
    {
        (Vector3 middle, Vector3 end) = LimbSolver.Bend(Vector3.Zero, new Vector3(0.3f, -0.3f, 0f), 0.3f, 0.25f, Vector3.UnitZ);
        TestRunner.AssertNear(Vector3.Distance(end, new Vector3(0.3f, -0.3f, 0f)), 0f, 1e-5f, "Goal in reach");
        TestRunner.AssertNear(middle.Length(), 0.3f, 1e-5f, "Upper length");
        TestRunner.AssertNear(Vector3.Distance(middle, end), 0.25f, 1e-5f, "Lower length");
        TestRunner.AssertTrue(middle.Z > 0.05f, "The joint sticks out towards the pole.");

        (_, end) = LimbSolver.Bend(Vector3.Zero, new Vector3(9f, 0f, 0f), 0.3f, 0.25f, Vector3.UnitZ);
        TestRunner.AssertNear(end.X, 0.549f, 1e-5f, "Goal out of reach");
    }

    private static void BoneComposition()
    {
        var parent = new BoneTransform(new Vector3(1f, 2f, 3f), Quaternion.CreateFromYawPitchRoll(0.4f, -0.7f, 1.1f), 0.5f);
        var child = new BoneTransform(new Vector3(-2f, 0.5f, 1f), Quaternion.CreateFromYawPitchRoll(-1.2f, 0.3f, 0.2f), 2f);
        var point = new Vector3(0.3f, -0.8f, 0.6f);
        Vector3 byBones = (parent * child).Apply(point);
        Vector3 byMatrices = Vector3.Transform(point, child.ToMatrix() * parent.ToMatrix());
        TestRunner.AssertNear(Vector3.Distance(byBones, byMatrices), 0f, 1e-5f, "Composition");
    }

    private static void GuardRifles()
    {
        var characters = Characters.Value;
        foreach (Soldier soldier in characters.Soldiers.Where(s => s.Models.Count > 1))
        {
            var body = characters.Models[soldier.Models[1].ModelIndex];
            var magazine = characters.Models[soldier.Models[2].ModelIndex];
            string id = soldier.IsHostile ? "fp_ak" : "rifle";
            TestRunner.AssertTrue(body.AssetPath == id + "_body" && magazine.AssetPath == id + "_magazine",
                "Wrong rifle or magazine for this soldier.");
            TestRunner.AssertTrue(body.LodLevels[0].Parts.All(p => p.Influences.Length == 0)
                && magazine.LodLevels[0].Parts.Any(p => p.Name.Contains("magazine", StringComparison.Ordinal)),
                "A guard rifle must have a detachable magazine and no first-person arms.");
        }
    }

    private static void SkinsLoad()
    {
        foreach (LoadedModelAsset model in Characters.Value.Models.Where(model => model.Skeleton!.Joints.Length > 0))
        {
            TestRunner.AssertTrue(model.LodLevels.Count == 3, $"{model.AssetPath} needs three detail levels.");
            TestRunner.AssertTrue(model.LodLevels[0].TriangleCount > 30_000 && model.LodLevels[2].TriangleCount < 6_000,
                $"{model.AssetPath} has unexpected detail: {model.LodLevels[0].TriangleCount} and {model.LodLevels[2].TriangleCount} triangles.");
            int joints = model.Skeleton!.Joints.Length;
            foreach (ModelPrimitivePart part in model.LodLevels.SelectMany(level => level.Parts))
            {
                TestRunner.AssertTrue(part.Influences.Length == part.VertexCount && part.Influences.All(influence =>
                    Math.Max(Math.Max(influence.Joint0, influence.Joint1), Math.Max(influence.Joint2, influence.Joint3)) < joints
                    && MathF.Abs(Vector4.Dot(influence.Weights, Vector4.One) - 1f) < 1e-4f), $"{model.AssetPath} {part.Name} has broken weights.");
            }
        }
    }

    private static void BrokenFiles()
    {
        string path = Path.GetTempFileName();
        try
        {
            byte[] clips = File.ReadAllBytes(Path.Combine(OutpostAssets.Root, "Animations", "soldier_moves.bin"));
            File.WriteAllBytes(path, clips[..(clips.Length / 2)]);
            TestRunner.AssertThrows<InvalidDataException>(() => MovementClips.Load(path), "Half a movement file");
            File.WriteAllText(path, "nothing of the kind");
            TestRunner.AssertThrows<InvalidDataException>(() => MovementClips.Load(path), "Not a movement file");
            File.WriteAllText(path, """{ "soldiers": [{ "modelId": "guard", "position": [1, 2], "yawDegrees": 0, "route": [[1, 2]] }] }""");
            TestRunner.AssertThrows<ConfigurationValidationException>(() => SoldierPlacement.Load(path), "A route of one point");
            File.WriteAllText(path, """{ "soldiers": [{ "modelId": "guard", "position": [1, 2], "unarmed": true }] }""");
            TestRunner.AssertTrue(SoldierPlacement.Load(path).Soldiers[0].Unarmed, "Unarmed placement ignored.");
            File.WriteAllText(path, """{ "left": [[1, 2, 3, 4, 5]], "right": [] }""");
            TestRunner.AssertThrows<ConfigurationValidationException>(() => WeaponGrip.Load(path), "One finger");
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void PatrolIsSound()
    {
        var session = new OutpostSession(OutpostAssets.LoadLevel(), soldiers: Characters.Value.Soldiers);
        Soldier guard = session.Soldiers.First(soldier => soldier.IsHostile && soldier.Patrols);
        for (int i = 0; i < 60; i++)
        {
            session.StepSimulation(default, Step);
        }

        Vector3 InWorld(Vector3 point) => Vector3.Transform(point,
            Matrix4x4.CreateRotationY(guard.YawRadians) * Matrix4x4.CreateTranslation(guard.Position.X, 0f, guard.Position.Y));

        float walked = 0f;
        float slid = 0f;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 3600; i++)
        {
            Vector2 from = guard.Position;
            (Vector3 leftBefore, Vector3 rightBefore) = (InWorld(guard.Rig.Ankles.Left), InWorld(guard.Rig.Ankles.Right));
            session.StepSimulation(default, Step);
            float moved = Vector2.Distance(from, guard.Position);
            walked += moved;
            if (moved > (1.05f * Step) + 1e-5f)
            {
                throw new InvalidOperationException($"The guard moved {moved / Step} m/s, faster than the approved patrol speed.");
            }

            (float left, float right) = guard.Rig.GripErrors;
            if (left > 0.001f || right > 0.001f)
            {
                throw new InvalidOperationException($"A hand left the rifle by {MathF.Max(left, right)} m.");
            }

            // The slower foot is the one that carries the weight.
            slid += MathF.Min(Vector3.Distance(leftBefore, InWorld(guard.Rig.Ankles.Left)),
                Vector3.Distance(rightBefore, InWorld(guard.Rig.Ankles.Right)));
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        TestRunner.AssertTrue(walked > 40f, $"The guard got stuck: walked {walked} m in a minute.");
        TestRunner.AssertTrue(slid / walked < 0.25f, $"The carrying foot slid {slid} m over {walked} m.");
        TestRunner.AssertTrue(allocated == 0, $"One minute of patrol allocated {allocated} bytes.");
    }

    private static readonly SoldierMotion Still = new(Vector3.Zero, 0f);

    internal static SoldierRig NewRig(bool unarmed = false, int model = 2)
    {
        string root = OutpostAssets.Root;
        IReadOnlyList<LoadedModelAsset> models = Characters.Value.Models;
        return new SoldierRig(models[model].Skeleton!, models[0].Skeleton!,
            WeaponGrip.Load(Path.Combine(root, "Data", "Weapons", "m4a1-grip.json")),
            MovementClips.Load(Path.Combine(root, "Animations", "soldier_moves.bin")), unarmed: unarmed);
    }

    private static float Flat(Vector2 _) => 0f;

    // The model also holds helper nodes that no part of the body hangs on.
    private static int[] RecordedBones(Skeleton skeleton) => [.. SoldierPose.Bones.Select(bone =>
        Array.FindIndex(skeleton.Names, name => name.StartsWith($"mixamorig:{bone}_", StringComparison.Ordinal)))];

    private static void HandsStayOn()
    {
        foreach (var (name, speed, motion) in new (string, float, SoldierMotion)[]
        {
            ("stand", 0f, Still), ("aim", 0f, Still with { AimPitchRadians = 0f }),
            ("aim up", 0f, Still with { AimPitchRadians = -0.5f }), ("aim down", 0f, Still with { AimPitchRadians = 0.5f }),
            ("crouch", 0f, Still with { Crouch = true }), ("crouch aim", 0f, Still with { Crouch = true, AimPitchRadians = 0f }),
            ("walk aim", 1.8f, Still with { AimPitchRadians = 0f }), ("run", 4f, Still), ("creep", 1.8f, Still with { Crouch = true })
        })
        {
            SoldierRig rig = NewRig();
            for (int i = 0; i < 240; i++)
            {
                rig.Update(motion with { Position = new Vector3(0f, 0f, speed * Step * i) }, Step, Flat);
                (float left, float right) = rig.GripErrors;
                if (i > 60 && MathF.Max(left, right) > 0.01f)
                {
                    throw new InvalidOperationException($"{name}: a hand is {MathF.Max(left, right)} m off the rifle.");
                }
            }

            if (motion.AimPitchRadians is float pitch)
            {
                var wanted = new Vector3(0f, -MathF.Sin(pitch), MathF.Cos(pitch));
                TestRunner.AssertTrue(Vector3.Dot(rig.Barrel, wanted) > 0.9999f, $"{name}: the rifle points to {rig.Barrel} instead of {wanted}.");
            }
        }
    }

    private static void RifleIsShouldered()
    {
        Skeleton rifle = Characters.Value.Models[0].Skeleton!;
        Vector3 On(SoldierRig rig, string node) => rig.Rifle.Apply(rifle.Rest[rifle.Find(node)].Translation);
        foreach (int man in new[] { 2, 3 })
        {
            foreach (var (name, speed, motion) in new (string, float, SoldierMotion)[]
            {
                ("at ease", 0f, Still), ("on patrol", Soldier.PatrolMetersPerSecond, Still), ("aiming", 0f, Still with { AimPitchRadians = 0f })
            })
            {
                SoldierRig rig = NewRig(model: man);
                for (int i = 0; i < 180; i++)
                {
                    rig.Update(motion with { Position = new Vector3(0f, 0f, speed * Step * i) }, Step, Flat);
                }

                (Vector3 shoulder, _, _) = rig.ArmJoints(isLeft: false);
                float away = Vector3.Distance(On(rig, "ShoulderAnchor"), shoulder);
                (Vector3 left, Vector3 elbow, Vector3 wrist) = rig.ArmJoints(isLeft: true);
                float bend = float.RadiansToDegrees(MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(elbow - left), Vector3.Normalize(wrist - elbow)), -1f, 1f)));
                float down = float.RadiansToDegrees(MathF.Asin(-rig.Barrel.Y));
                bool aims = motion.AimPitchRadians is not null;
                string found = $"{name}, model {man}: the stock is {away:F3} m from the shoulder joint, the left elbow bends {bend:F0} degrees, the muzzle hangs {down:F0} degrees.";
                TestRunner.AssertTrue(away < (aims ? 0.24f : 0.2f), found);
                TestRunner.AssertTrue(bend > 25f, found);
                TestRunner.AssertTrue(aims ? MathF.Abs(down) < 1f : down is > 20f and < 50f, found);
            }
        }
    }

    private static void FeetDoNotSlide() => FeetDoNotSlide(NewRig());

    private static void FeetDoNotSlide(SoldierRig rig)
    {
        float yaw = 0f;
        void Run(string name, int steps, bool crouch, float? aim, float spin)
        {
            Span<float> slid = stackalloc float[2];
            Vector3 InWorld(Vector3 point) => Vector3.Transform(point, Matrix4x4.CreateRotationY(yaw));
            for (int i = 0; i < steps; i++)
            {
                Vector3 left = InWorld(rig.Ankles.Left);
                Vector3 right = InWorld(rig.Ankles.Right);
                yaw += i < steps * 0.7f ? spin * Step : 0f;
                rig.Update(new SoldierMotion(Vector3.Zero, yaw) { Crouch = crouch, AimPitchRadians = aim }, Step, Flat);
                for (int foot = 0; foot < 2; foot++)
                {
                    Vector3 was = foot == 0 ? left : right;
                    Vector3 now = InWorld(foot == 0 ? rig.Ankles.Left : rig.Ankles.Right);
                    // A foot on its way up or down, or well off the ground, is stepping.
                    if (MathF.Abs(now.Y - was.Y) < 0.002f && now.Y < 0.175f)
                    {
                        slid[foot] += Vector2.Distance(new Vector2(now.X, now.Z), new Vector2(was.X, was.Z));
                    }
                }
            }

            TestRunner.AssertTrue(name == "settle" || MathF.Max(slid[0], slid[1]) <= 0.1f, $"{name}: feet dragged {slid[0]:F2} and {slid[1]:F2} m.");
        }

        Run("settle", 60, false, null, 0f);
        Run("turn left", 240, false, null, 1.2f);
        Run("turn right, aiming", 240, false, 0f, -2f);
        Run("kneel", 90, true, 0f, 0f);
        Run("turn left, kneeling", 240, true, 0f, 1.2f);
        Run("turn right, kneeling", 240, true, null, -2f);
        Run("get up", 90, false, 0f, 0f);
    }

    private static void NothingSnaps() => NothingSnaps(NewRig());

    private static void NothingSnaps(SoldierRig rig)
    {
        Skeleton skeleton = Characters.Value.Models[2].Skeleton!;
        int[] bones = RecordedBones(skeleton);
        Vector3 place = Vector3.Zero;
        Vector3 velocity = Vector3.Zero;
        float yaw = 0f;
        bool first = true;
        void Run(string name, int steps, Func<int, SoldierMotion> next)
        {
            for (int i = 0; i < steps; i++)
            {
                BoneTransform[] was = rig.Global.ToArray();
                rig.Update(next(i), Step, Flat);
                foreach (int bone in first ? [] : bones)
                {
                    float far = Vector3.Distance(rig.Global[bone].Translation, was[bone].Translation);
                    float turned = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(rig.Global[bone].Rotation, was[bone].Rotation)))) * 180f / MathF.PI;
                    if (far > 0.12f || turned > 20f)
                    {
                        throw new InvalidOperationException($"{name}, step {i}: {skeleton.Names[bone]} jumped {far:F3} m and {turned:F0} degrees.");
                    }
                }

                first = false;
            }
        }

        // Speeds build up as those of the soldiers do.
        SoldierMotion Go(Vector3 wanted)
        {
            Vector3 change = wanted - velocity;
            velocity += change.Length() > 9f * Step ? Vector3.Normalize(change) * 9f * Step : change;
            place += velocity * Step;
            return new SoldierMotion(place, yaw);
        }

        Run("idle", 300, _ => Still);
        Run("raise", 60, _ => Still with { AimPitchRadians = 0f });
        Run("crouch", 60, _ => Still with { AimPitchRadians = 0f, Crouch = true });
        Run("up", 60, _ => Still with { AimPitchRadians = 0f });
        Run("aim up", 60, _ => Still with { AimPitchRadians = -0.6f });
        Run("aim down", 60, _ => Still with { AimPitchRadians = 0.6f });
        Run("lower", 60, _ => Still);
        Run("watch", 60, _ => Still with { LookAt = new Vector3(4f, 1.7f, 2f) });
        Run("watch the other side", 60, _ => Still with { LookAt = new Vector3(-4f, 1.7f, 2f) });
        Run("look away", 60, _ => Still);
        Run("turn", 240, i => { yaw += i < 200 ? 2.2f * Step : 0f; return new SoldierMotion(place, yaw); });
        Run("turn back", 150, i => { yaw -= i < 45 ? 3f * Step : 0f; return new SoldierMotion(place, yaw); });
        Run("walk off", 90, _ => Go(Vector3.UnitZ * 1.2f));
        Run("run off", 90, _ => Go(Vector3.UnitZ * 4f));
        Run("stop", 90, _ => Go(Vector3.Zero) with { AimPitchRadians = 0f });
        Run("to the left", 90, _ => Go(Vector3.UnitX * 1.8f) with { AimPitchRadians = 0f });
        Run("to the right", 90, _ => Go(Vector3.UnitX * -1.8f) with { AimPitchRadians = 0f });
        Run("back and down", 90, _ => Go(Vector3.UnitZ * -1.8f) with { Crouch = true });
        Run("stand", 90, _ => Go(Vector3.Zero) with { AimPitchRadians = 0f });
        Run("die aiming", 150, i => new SoldierMotion(place, yaw) { Fall = new SoldierFall(SoldierDeath.Front, i * Step) });
    }

    private static void ReelingIsSound()
    {
        Skeleton skeleton = Characters.Value.Models[2].Skeleton!;
        int[] bones = RecordedBones(skeleton);
        foreach (bool kneels in new[] { false, true })
        {
            foreach (Vector2 push in new Vector2[] { new(0f, -1f), new(0f, 1f), new(1f, 0f), new(-1f, 0f) })
            {
                SoldierRig rig = NewRig();
                SoldierMotion ready = Still with { AimPitchRadians = 0f, Crouch = kneels };
                for (int i = 0; i < 120; i++)
                {
                    rig.Update(ready, Step, Flat);
                }

                string name = $"Pushed {push}{(kneels ? ", kneeling" : "")}";
                float height = rig.Global[rig.HeadBone].Translation.Y;
                float lowest = height;
                Vector3 place = Vector3.Zero;
                // A second hit in the middle must not make them jump either.
                for (int i = 0; i < 260; i++)
                {
                    float seconds = (i < 40 ? i : i - 40) * Step;
                    BoneTransform[] was = rig.Global.ToArray();
                    float speed = kneels ? 0f : MathF.Max(0f, 1f - (seconds / 0.6f));
                    place += new Vector3(push.X, 0f, push.Y) * (speed * Step);
                    rig.Update(ready with
                    {
                        Position = place,
                        AimPitchRadians = seconds < 2f ? null : 0f,
                        Stagger = seconds < 2f ? new SoldierStagger(push, seconds) : null
                    }, Step, Flat);
                    foreach (int bone in bones)
                    {
                        float far = Vector3.Distance(rig.Global[bone].Translation, was[bone].Translation);
                        float turned = 2f * MathF.Acos(MathF.Min(1f, MathF.Abs(Quaternion.Dot(rig.Global[bone].Rotation, was[bone].Rotation)))) * 180f / MathF.PI;
                        TestRunner.AssertTrue(far < 0.12f && turned < 20f, $"{name}, step {i}: {skeleton.Names[bone]} jumped {far:F3} m and {turned:F0} degrees.");
                    }

                    (float left, float right) = rig.GripErrors;
                    TestRunner.AssertTrue(MathF.Max(left, right) < 0.01f, $"{name}, step {i}: a hand is {MathF.Max(left, right)} m off the rifle.");
                    float ankle = MathF.Min(rig.Ankles.Left.Y, rig.Ankles.Right.Y);
                    TestRunner.AssertTrue(ankle > 0.08f, $"{name}, step {i}: a foot is in the ground, its ankle at {ankle} m.");
                    lowest = MathF.Min(lowest, rig.Global[rig.HeadBone].Translation.Y);
                }

                TestRunner.AssertTrue(height - lowest > (kneels ? 0.1f : 0.2f), $"{name}: the head comes down by {height - lowest} m only.");
                TestRunner.AssertNear(rig.Global[rig.HeadBone].Translation.Y, height, 0.03f, $"{name}: upright again");
            }
        }
    }

    private static void DeathsEndOnTheGround()
    {
        foreach (SoldierDeath death in Enum.GetValues<SoldierDeath>())
        {
            SoldierRig rig = NewRig();
            SoldierMotion motion = Still with { AimPitchRadians = 0f, Crouch = death == SoldierDeath.Crouching };
            for (int i = 0; i < 90; i++)
            {
                rig.Update(motion, Step, Flat);
            }

            float hold = Vector3.Distance(rig.Wrists.Right, rig.Rifle.Translation);
            for (int i = 0; i < 270; i++)
            {
                rig.Update(motion with { Fall = new SoldierFall(death, i * Step) }, Step, Flat);
            }

            BoneTransform[] body = rig.Global.ToArray();
            float highest = RecordedBones(Characters.Value.Models[2].Skeleton!).Max(bone => body[bone].Translation.Y);
            TestRunner.AssertTrue(highest < 0.5f, $"{death}: something still stands {highest} m up.");
            TestRunner.AssertNear(Vector3.Distance(rig.Wrists.Right, rig.Rifle.Translation), hold, 0.001f, $"{death}: rifle in the hand");
        }
    }

    private static void RunGaze()
    {
        foreach (bool free in new[] { false, true })
        {
            SoldierRig rig = NewRig(free);
            for (int i = 0; i < 180; i++)
            {
                rig.Update(new SoldierMotion(Vector3.UnitZ * (i * Step * 3.1f), 0f), Step, Flat);
                if (i > 60) TestRunner.AssertTrue(MathF.Abs(rig.Gaze.Y) < 0.08f, "Run looks away from the horizon.");
            }
        }
    }

    private static void LegsAreUpright()
    {
        int[] bones = RecordedBones(Characters.Value.Models[2].Skeleton!);
        int Bone(string name) => bones[Array.IndexOf(SoldierPose.Bones, name)];
        foreach (var (name, speed, aim, most) in new (string, float, float?, float)[]
        {
            ("patrol", 1.05f, null, 24f), ("search", 2.4f, null, 28f), ("run", 3.1f, null, 36f),
            ("walk aiming", 1.8f, 0f, 42f), ("back away aiming", -1.8f, 0f, 42f)
        })
        {
            SoldierRig rig = NewRig();
            float bend = 0f;
            float lowest = 9f;
            float highest = 0f;
            for (int i = 0; i < 480; i++)
            {
                rig.Update(new SoldierMotion(Vector3.UnitZ * (i * Step * speed), 0f) { AimPitchRadians = aim }, Step, Flat);
                if (i < 120)
                {
                    continue;
                }

                // The lower foot is the one that carries the weight.
                string side = rig.Ankles.Left.Y < rig.Ankles.Right.Y ? "Left" : "Right";
                Vector3 knee = rig.Global[Bone(side + "Leg")].Translation;
                Vector3 thigh = Vector3.Normalize(knee - rig.Global[Bone(side + "UpLeg")].Translation);
                Vector3 shin = Vector3.Normalize(rig.Global[Bone(side + "Foot")].Translation - knee);
                bend += MathF.Acos(Math.Clamp(Vector3.Dot(thigh, shin), -1f, 1f)) * 180f / MathF.PI / 360f;
                float hips = rig.Global[Bone("Hips")].Translation.Y;
                lowest = MathF.Min(lowest, hips);
                highest = MathF.Max(highest, hips);
            }

            TestRunner.AssertTrue(bend > 10f && bend < most, $"{name}: the carrying knee is bent by {bend:F0} degrees.");
            TestRunner.AssertTrue(highest - lowest < 0.09f, $"{name}: the hips bob by {highest - lowest:F3} m.");
        }
    }

    private static void FreeHands()
    {
        for (int model = 2; model <= 3; model++)
        {
            SoldierRig rig = NewRig(true, model);
            Skeleton skeleton = Characters.Value.Models[model].Skeleton!;
            int hips = RecordedBones(skeleton)[0];
            int[] fingers = [.. Enumerable.Range(0, skeleton.Names.Length).Where(i =>
                skeleton.Names[i].Contains("Hand", StringComparison.Ordinal) && skeleton.Names[i].Contains("4_", StringComparison.Ordinal))];
            TestRunner.AssertTrue(fingers.Length == 10, "Missing fingertips.");
            Vector3 at = Vector3.Zero;
            foreach (float speed in new[] { 0f, 1.05f, 2.4f, 3.1f, 0f })
            {
                float slip = 0f;
                for (int i = 0; i < 180; i++)
                {
                    Vector3 oldLeft = at + rig.Ankles.Left;
                    Vector3 oldRight = at + rig.Ankles.Right;
                    at.Z += speed * Step;
                    rig.Update(new SoldierMotion(at, 0f) { Crouch = speed == 0f && i > 90 }, Step, Flat);
                    if (speed == Soldier.PatrolMetersPerSecond && i >= 60)
                    {
                        slip += MathF.Min(Vector3.Distance(oldLeft, at + rig.Ankles.Left),
                            Vector3.Distance(oldRight, at + rig.Ankles.Right));
                    }
                    float centre = rig.Global[hips].Translation.X;
                    var (left, right) = rig.Wrists;
                    TestRunner.AssertTrue(left.X - centre > 0.18f && centre - right.X > 0.18f, "Wrist crossed the torso.");
                    foreach (int tip in fingers)
                    {
                        float side = skeleton.Names[tip].Contains("Left", StringComparison.Ordinal) ? 1f : -1f;
                        TestRunner.AssertTrue((rig.Global[tip].Translation.X - centre) * side > 0.13f, "Finger crossed the torso.");
                    }
                    if (i > 90 && speed > 0f)
                    {
                        float stride = rig.Ankles.Left.Z - rig.Ankles.Right.Z;
                        if (MathF.Abs(stride) > 0.35f)
                            TestRunner.AssertTrue((left.Z - right.Z) * stride < 0f, "Hand and foot lead on the same side.");
                    }
                }
                if (speed == Soldier.PatrolMetersPerSecond)
                    TestRunner.AssertTrue(slip / (120f * Step * speed) < 0.25f, $"Unarmed patrol dragged a foot {slip} m.");
            }

            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 600; i++)
            {
                at.Z += 3.1f * Step;
                rig.Update(new SoldierMotion(at, 0f), Step, Flat);
            }
            TestRunner.AssertTrue(GC.GetAllocatedBytesForCurrentThread() == start, "Unarmed movement allocated.");
        }
    }

    private static void BalancedStance()
    {
        SoldierRig rig = NewRig();
        int[] bones = RecordedBones(Characters.Value.Models[2].Skeleton!);
        int head = bones[Array.IndexOf(SoldierPose.Bones, "Head")];
        rig.Update(Still with { AimPitchRadians = 0f }, Step, Flat);
        for (int i = 0; i < 120; i++)
        {
            rig.Update(Still, Step, Flat);
            if (i < 75) continue;

            Vector3 up = Vector3.Transform(Vector3.UnitY, rig.Global[head].Rotation);
            TestRunner.AssertTrue(up.Y > 0.99f, "Head tips sideways at rest.");
            Vector3 spread = rig.Ankles.Left - rig.Ankles.Right;
            TestRunner.AssertTrue(MathF.Abs(spread.Z) < 0.15f && MathF.Abs(spread.X) > 0.2f,
                "Boots should settle under the hips after aiming.");
        }
    }

    private static void LevelGaze()
    {
        SoldierRig rig = NewRig();
        rig.Update(Still, Step, Flat);
        TestRunner.AssertNear(rig.Gaze.Y, 0f, 0.02f, "Standing gaze");
        for (int i = 0; i < 90; i++)
        {
            rig.Update(Still with { AimPitchRadians = 0f }, Step, Flat);
        }
        TestRunner.AssertNear(rig.Gaze.Y, 0f, 0.02f, "Looking along level sights");
    }

    private static void BodyFollowsHead()
    {
        // The player walks round Kestrel once, as people do, and stops here and there.
        OutpostCharacters characters = Characters.Value;
        Skeleton skeleton = characters.Models[3].Skeleton!;
        var kestrel = new Soldier(NewRig(model: 3), skeleton, 3, 0, new SoldierPlacement.Entry("kestrel", [0f, 0f], 0f, WatchesPlayer: true));
        var floor = new CollisionWorld([]);
        float angle = 0f;
        float worst = 0f;
        float settled = 0f;
        for (int i = 0; i < 2400; i++)
        {
            bool walks = i % 480 < 240;
            angle += walks ? 0.9f * Step : 0f;
            kestrel.Update(Step, floor, new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * 2.2f);
            float head = MathF.Atan2(kestrel.Rig.Gaze.X, kestrel.Rig.Gaze.Z);
            worst = MathF.Max(worst, MathF.Abs(MathF.IEEERemainder(head - kestrel.Rig.ChestYaw, MathF.Tau)));
            if (i % 480 == 479)
            {
                settled = MathF.Max(settled, MathF.Abs(MathF.IEEERemainder(angle - kestrel.YawRadians - head, MathF.Tau)));
            }
        }

        TestRunner.AssertTrue(worst < 0.95f, $"The head turned {worst} rad away from the chest.");
        TestRunner.AssertTrue(settled < 0.15f, $"Kestrel looks {settled} rad past somebody who stands still.");
    }

    private static void HeadFollows()
    {
        // Each starts afresh, so that the idle scan is at the same point every time.
        float Watch(Vector3? target)
        {
            SoldierRig rig = NewRig();
            for (int i = 0; i < 120; i++)
            {
                rig.Update(Still with { LookAt = target }, Step, Flat);
            }

            return MathF.Atan2(rig.Gaze.X, rig.Gaze.Z);
        }

        TestRunner.AssertNear(Watch(new Vector3(3f, 1.6f, 3f)), MathF.PI / 4f, 0.08f, "Target to the left");
        TestRunner.AssertNear(Watch(new Vector3(-3f, 1.6f, 3f)), -MathF.PI / 4f, 0.08f, "Target to the right");
        TestRunner.AssertTrue(MathF.Abs(Watch(new Vector3(-5f, 1.6f, 0.1f))) < 1.25f, "The neck has a limit.");
        TestRunner.AssertNear(Watch(new Vector3(0.2f, 1.6f, -4f)), Watch(null), 1e-4f, "Nobody looks behind their own back");
    }
}
