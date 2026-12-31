using System.Numerics;
using Dustline.Engine.Animation;
using Dustline.Engine.Physics;
using Dustline.Game.Characters.Hands;

namespace Dustline.Game.Characters.Soldiers;

/// <summary>
/// Poses one soldier, planting feet and guiding either free hands or a two-handed rifle grip.
/// Works in the soldier's own space (Y up, facing +Z, feet at the origin). Allocates nothing after construction.
/// </summary>
/// <remarks>Ported from <c>GameInRust/native/src/rig.rs</c>, whose measurements fit this skeleton.</remarks>
public sealed class SoldierRig
{
    // Where the model's own hips stand, taken out so that recorded hips decide.
    private static readonly Vector3 ModelOffset = new(-0.176f, 0f, 0.042f);
    private const float RestHipsHeight = 1.056f;
    private const float RifleScale = 0.48f;
    // Height of the ankle and of the root of the toes over the ground a foot stands on.
    private const float AnkleHeight = 0.128f;
    private const float ToeHeight = 0.041f;
    // Height of the middle of a knee over the ground it lies on.
    private const float KneeHeight = 0.065f;
    private const float FootReachMeters = 0.25f;
    // The recorded walks and runs crouch. The hips rise by up to this part of what the legs have to spare,
    // and hardly at all when that is less than the bend below, which keeps the knees from locking.
    private const float Uprightness = 0.7f;
    private const float KneeBendMeters = 0.005f;
    // Further than this in one step is a new place, not a movement.
    private const float JumpMeters = 0.6f;
    // The recordings of deaths are played a little faster than they were made.
    private const float DeathSpeed = 1.25f;
    // A neck and shoulders turn the head this far. Whoever is further round is out of sight.
    private const float LookYawLimit = 1.15f;
    // Measured from the chest, which the rifle already turns to the side.
    private const float NeckYawLimit = 0.8f;
    // The part of the way from chest to target that the back takes on, up to a limit.
    private const float LookFromBack = 0.5f;
    private const float BackYawLimit = 0.8f;
    private const float LookPitchLimit = 0.5f;
    private const float LookGiveUp = 1.9f;
    // How far the magazine comes out of the rifle, in the rifle's own units.
    private const float MagazineDrop = 0.38f;
    private const float ReloadBlendPerSecond = 7f;
    // A hit: how far it throws the upper body, how far they then double over, and how far the knees give.
    private const float ThrowRadians = 0.38f;
    private const float BendRadians = 0.72f;
    private const float KneesGiveMeters = 0.15f;
    // At ease the rifle hangs from the right shoulder across the chest: how far to the left of it and down it points.
    private const float EaseYaw = 1.15f;
    private const float EasePitch = 0.6f;
    // Behind the sights the neck bends until the cheek lies on the stock. The gaze stays level.
    private const float CheekRadians = 0.5f;
    private const float CantRadians = 0.16f;
    // The end of the stock before the shoulder joint.
    private const float StockAheadMeters = 0.14f;
    // No arms swing a rifle up and down faster.
    private const float MostPitchPerSecond = 5f;
    private const float LeftPalmThickness = 0.089f;
    private const float RightPalmThickness = 0.067f;

    private const float JawRadians = 0.12f;

    /// <summary>How long a reload takes.</summary>
    public const float ReloadSeconds = 2.1f;

    private readonly record struct Limb(int Upper, int Lower, int End, float UpperLength, float LowerLength);

    private sealed class Arm(Limb limb, SoldierHand hand, BoneTransform wristOnRifle, int elbowPad, float side)
    {
        public readonly Limb Limb = limb;
        public readonly SoldierHand Hand = hand;
        /// <summary>Where the wrist belongs while the hand is on the rifle.</summary>
        public readonly BoneTransform WristAtRest = wristOnRifle;
        /// <summary>Where it belongs now, in the rifle's space but in meters.</summary>
        public BoneTransform WristOnRifle = wristOnRifle;
        public readonly int ElbowPad = elbowPad;
        public readonly float Side = side;
        public Vector3 Pole;
        public float ForearmTurn;
    }

    private readonly Skeleton _skeleton;
    private readonly MovementClips _clips;
    private readonly SoldierMovement _movement;
    private readonly SoldierFeet _feet = new();
    private readonly SoldierPoseMix _mix = new();
    private readonly FingerAngles _relaxed;
    private readonly FingerAngles _leftFingers;
    private readonly FingerAngles _magazineFingers;
    private readonly FingerAngles _openFingers;
    private readonly BoneTransform _wristOnMagazine;
    private readonly Vector3 _muzzle;
    private readonly Vector3 _stockEnd;
    private readonly BoneTransform[] _local;
    private readonly BoneTransform[] _global;
    private readonly int[] _places;
    private readonly int[] _poseParents;
    private readonly int _root;
    private readonly Quaternion _aboveHips;
    private readonly int _jaw;
    private readonly Vector3 _jawAxis;
    private float _gesture;
    private float _gestured;
    private readonly Arm _leftArm;
    private readonly Arm _rightArm;
    private readonly Limb[] _legs;
    private readonly SoldierPose _pose = new();
    private readonly SoldierPose _last = new();

    private Vector3 _place;
    private Vector3 _rootOffset;
    private float _pitch;
    private float _flinch;
    private float _thrown;
    private float _bent;
    private Vector2 _push;
    private float _kick;
    private float _lower;
    private float _grab;
    private float _pull;
    private float _lookAmount;
    private float _lookYaw;
    private float _lookPitch;
    private BoneTransform _rifleInHand;
    private bool _fresh = true;
    private float _lastHipHeight = float.MaxValue;
    internal bool Stepped { get; private set; }

    /// <param name="skeleton">The soldiers' skeleton with its skin.</param>
    /// <param name="rifle">The rifle's nodes, with <c>Grip_L</c> and <c>Grip_R</c> where the palms lie and
    /// <c>ShoulderAnchor</c> at the end of the stock.</param>
    /// <param name="grip">How the fingers close on that rifle.</param>
    /// <param name="clips">Recorded movement.</param>
    /// <param name="startSeconds">Offset into the idle clip, so that two soldiers do not breathe in step.</param>
    /// <param name="unarmed">Keep both hands free for the lifetime of this rig.</param>
    public SoldierRig(Skeleton skeleton, Skeleton rifle, WeaponGrip grip, MovementClips clips, float startSeconds = 0f, bool unarmed = false)
    {
        Unarmed = unarmed;
        _skeleton = skeleton;
        _clips = clips;
        _movement = new SoldierMovement(clips, startSeconds);
        _relaxed = FingerAngles.From(grip.Relaxed);
        _leftFingers = FingerAngles.From(grip.Left);
        _magazineFingers = FingerAngles.From(grip.Magazine);
        _openFingers = FingerAngles.From(grip.Open);
        _muzzle = rifle.Rest[rifle.Find("Muzzle")].Translation;
        // Every sight is as high over the middle of its gun, but the stocks are not.
        _stockEnd = rifle.Rest[rifle.Find("ShoulderAnchor")].Translation with { Y = 0.04f };
        _local = [.. skeleton.Rest];
        _global = new BoneTransform[_local.Length];

        // Exported names look like "mixamorig:LeftArm_012".
        int Search(string name) => Array.FindIndex(skeleton.Names, node =>
            node.StartsWith("mixamorig:", StringComparison.Ordinal)
            && node.AsSpan(10, Math.Max(0, node.LastIndexOf('_') - 10)).SequenceEqual(name));
        int Find(string name) => Search(name) is var index and >= 0
            ? index
            : throw new InvalidDataException($"The soldier's skeleton has no bone '{name}'.");

        _places = Array.ConvertAll(SoldierPose.Bones, Find);
        _poseParents = Array.ConvertAll(_places, bone => Array.IndexOf(_places, skeleton.Parents[bone]));
        _root = _places[0];
        while (skeleton.Parents[_root] >= 0)
        {
            _root = skeleton.Parents[_root];
        }

        PlaceRoot(ModelOffset);
        skeleton.Spread(_local, _global);
        _aboveHips = _global[skeleton.Parents[_places[0]]].Rotation;

        // Seen from the jaw, the way across the body, round which it opens. Masked faces have none.
        _jaw = Search("Jaw");
        _jawAxis = _jaw < 0 ? Vector3.UnitX : Vector3.Transform(Vector3.UnitX, Quaternion.Inverse(_global[_jaw].Rotation));

        Limb Measure(string upper, string lower, string end)
        {
            (int a, int b, int c) = (Find(upper), Find(lower), Find(end));
            return new Limb(a, b, c, Vector3.Distance(_global[a].Translation, _global[b].Translation),
                Vector3.Distance(_global[b].Translation, _global[c].Translation));
        }

        Arm MakeArm(string side, bool isLeft)
        {
            Limb limb = Measure($"{side}Arm", $"{side}ForeArm", $"{side}Hand");
            float thickness = (isLeft ? LeftPalmThickness : RightPalmThickness) * RifleScale;
            var hand = new SoldierHand(skeleton, Find, isLeft, thickness, _global[limb.End].Scale);
            BoneTransform socket = PalmOffset.Apply(rifle.Rest[rifle.Find(isLeft ? "Grip_L" : "Grip_R")], isLeft ? grip.LeftOffset : grip.RightOffset);
            BoneTransform wrist = hand.WristFor(socket with { Translation = socket.Translation * RifleScale });
            hand.Close(Unarmed ? _relaxed : FingerAngles.From(isLeft ? grip.Left : grip.Right), _local);
            int pad = Array.FindIndex(skeleton.Names, name => name.StartsWith($"{side}_Elbow_Pads", StringComparison.Ordinal));
            return new Arm(limb, hand, wrist, pad, isLeft ? 1f : -1f);
        }

        _leftArm = MakeArm("Left", isLeft: true);
        _rightArm = MakeArm("Right", isLeft: false);
        BoneTransform magazine = PalmOffset.Apply(rifle.Rest[rifle.Find("ReloadTarget")], grip.MagazineOffset);
        _wristOnMagazine = _leftArm.Hand.WristFor(magazine with { Translation = magazine.Translation * RifleScale });
        _legs = [Measure("LeftUpLeg", "LeftLeg", "LeftFoot"), Measure("RightUpLeg", "RightLeg", "RightFoot")];
    }

    public bool Unarmed { get; }

    /// <summary>How far the mouth is open, from 0 to 1.</summary>
    public float MouthOpen { get; private set; }

    /// <summary>Opens the mouth this far. Lips do not jump.</summary>
    internal void Speak(float open, float deltaSeconds)
    {
        MouthOpen += (open - MouthOpen) * (1f - MathF.Exp(-28f * deltaSeconds));
        if (_jaw >= 0) Turn(_jaw, _skeleton.Rest[_jaw].Rotation * Quaternion.CreateFromAxisAngle(_jawAxis, MouthOpen * JawRadians));
    }

    /// <summary>The rifle in the soldier's own space after the last <see cref="Update"/>.</summary>
    public BoneTransform Rifle { get; private set; }

    /// <summary>The rifle's magazine, which leaves it during a reload.</summary>
    public BoneTransform Magazine => Rifle * new BoneTransform(new Vector3(0f, -MagazineDrop * _pull, 0f), Quaternion.Identity, 1f);

    /// <summary>The end of the barrel in the soldier's own space.</summary>
    public Vector3 Muzzle => Rifle.Apply(_muzzle);

    /// <summary>Every node in the soldier's own space after the last <see cref="Update"/>.</summary>
    public ReadOnlySpan<BoneTransform> Global => _global;

    /// <summary>Where both ankles are in the soldier's own space, left first.</summary>
    public (Vector3 Left, Vector3 Right) Ankles => (_global[_legs[0].End].Translation, _global[_legs[1].End].Translation);

    /// <summary>Where both wrists are in the soldier's own space, left first.</summary>
    public (Vector3 Left, Vector3 Right) Wrists => (_global[_leftArm.Limb.End].Translation, _global[_rightArm.Limb.End].Translation);

    /// <summary>Shoulder, elbow and wrist of an arm in the soldier's own space, for the editor.</summary>
    public (Vector3 Shoulder, Vector3 Elbow, Vector3 Wrist) ArmJoints(bool isLeft)
    {
        Limb limb = (isLeft ? _leftArm : _rightArm).Limb;
        return (_global[limb.Upper].Translation, _global[limb.Lower].Translation, _global[limb.End].Translation);
    }

    /// <summary>Distance from each wrist to its rifle target, in meters. Only meaningful for armed rigs.</summary>
    public (float Left, float Right) GripErrors => (GripError(_leftArm), GripError(_rightArm));

    /// <summary>The way the chest faces in the soldier's own space, in radians: positive to the left.</summary>
    public float ChestYaw
    {
        get
        {
            Vector3 across = Vector3.Transform(Vector3.UnitX, _pose.Turns[SoldierPose.Chest]);
            return -MathF.Atan2(across.Z, across.X);
        }
    }

    /// <summary>The way the head faces in the soldier's own space.</summary>
    public Vector3 Gaze => Vector3.Transform(Vector3.UnitZ, _global[_places[SoldierPose.Head]].Rotation);

    /// <summary>The way the rifle points in the soldier's own space.</summary>
    public Vector3 Barrel => Vector3.Transform(-Vector3.UnitZ, Rifle.Rotation);

    internal int HeadBone => _places[SoldierPose.Head];

    /// <summary>Whether they are at least half way down on a knee.</summary>
    public bool IsKneeling => _movement.Low > 0.5f;

    /// <summary>How far a body goes as it falls: to the left, and forwards, in meters.</summary>
    public Vector2 DeathTravel(SoldierDeath death) => _clips.Death(death).Travel;

    /// <summary>Distance along a ray in the soldier's own space to the body, and whether it meets the head.</summary>
    public (float Distance, bool IsHead)? Raycast(Vector3 origin, Vector3 direction)
    {
        Vector3 At(int bone) => _global[bone].Translation;
        Vector3 head = At(_places[SoldierPose.Head]);
        Vector3 chest = At(_places[SoldierPose.Chest]);
        ReadOnlySpan<Capsule> shapes =
        [
            new(head + new Vector3(0f, 0.05f, 0f), head + new Vector3(0f, 0.13f, 0f), 0.125f),
            new(At(_places[0]), chest + new Vector3(0f, 0.12f, 0f), 0.21f),
            new(At(_legs[0].Upper), At(_legs[0].Lower), 0.1f),
            new(At(_legs[0].Lower), At(_legs[0].End), 0.085f),
            new(At(_legs[1].Upper), At(_legs[1].Lower), 0.1f),
            new(At(_legs[1].Lower), At(_legs[1].End), 0.085f)
        ];
        (float Distance, bool IsHead)? first = null;
        for (int i = 0; i < shapes.Length; i++)
        {
            if (shapes[i].Raycast(origin, direction) is float distance && !(distance >= first?.Distance))
            {
                first = (distance, i == 0);
            }
        }

        return first;
    }

    /// <summary>Forgets the last pose, for a soldier who starts over somewhere else.</summary>
    public void Reset()
    {
        _fresh = true;
        _lastHipHeight = float.MaxValue;
        Stepped = false;
        _leftArm.Hand.Close(Unarmed ? _relaxed : _leftFingers, _local);
    }

    /// <summary>Moves on by one step and poses the skeleton.</summary>
    /// <param name="motion">What the soldier does.</param>
    /// <param name="deltaSeconds">Time since the last step.</param>
    /// <param name="groundHeight">World height of the ground at X/Z.</param>
    public void Update(in SoldierMotion motion, float deltaSeconds, Func<Vector2, float> groundHeight)
    {
        if (motion.Fall is SoldierFall fall)
        {
            Fall(motion, fall, deltaSeconds, groundHeight);
            return;
        }

        _fresh |= Vector2.Distance(Flat(motion.Position), Flat(_place)) > JumpMeters;
        _place = motion.Position;
        SoldierMotion action = Unarmed ? motion with { AimPitchRadians = null, Kick = 0f, ReloadLeft = 0f } : motion;
        float before = _movement.Cycle;
        _movement.Update(action, deltaSeconds, _fresh, _pose);
        Stepped = _movement.Pace > 0.5f && (_movement.Cycle < before || (before < 0.5f && _movement.Cycle >= 0.5f));
        float pitch = action.AimPitchRadians ?? 0f;
        float most = deltaSeconds * MostPitchPerSecond;
        _pitch = _fresh ? pitch : _pitch + Math.Clamp((pitch - _pitch) * MathF.Min(1f, deltaSeconds * 9f), -most, most);

        _flinch = _fresh ? 0f : _flinch + Math.Clamp(motion.Flinch - _flinch, -deltaSeconds * 14f, deltaSeconds * 14f);
        Reel(motion.Stagger, deltaSeconds);
        _kick = action.Kick;
        if (!Unarmed) FollowReload(action.ReloadLeft, deltaSeconds);
        float swing = Unarmed ? MathF.Cos(_movement.Cycle * MathF.Tau) * ((0.16f * _movement.Pace) + (0.14f * _movement.Running)) : 0f;
        TurnUpperBody(motion.YawRadians, swing);
        TurnHead(motion, deltaSeconds);
        Wear(0f);
        PlantFeet(motion, deltaSeconds, groundHeight);
        _gesture += (motion.Gesture - _gesture) * (_fresh ? 1f : 1f - MathF.Exp(-4f * deltaSeconds));
        _gestured += deltaSeconds;
        if (Unarmed)
        {
            // Follow the same stride phase as the legs, even when changing pace.
            SwingArm(_leftArm, swing);
            SwingArm(_rightArm, swing);
        }
        else
        {
            HoldRifle(deltaSeconds);
        }
        _skeleton.Spread(_local, _global);
        RememberForFall();
        _fresh = false;
    }

    /// <summary>The hit throws the upper body along, then they double over it and straighten up again.</summary>
    private void Reel(SoldierStagger? stagger, float deltaSeconds)
    {
        float seconds = stagger?.Seconds ?? float.MaxValue;
        float thrown = SoldierMovement.Smooth(seconds, 0f, 0.1f) * (1f - SoldierMovement.Smooth(seconds, 0.12f, 0.6f));
        float bent = SoldierMovement.Smooth(seconds, 0.15f, 0.6f) * (1f - SoldierMovement.Smooth(seconds, 1.3f, 2f));
        // A second hit starts over, but no body does.
        float Near(float now, float to, float rate) => _fresh ? to : now + Math.Clamp(to - now, -deltaSeconds * rate, deltaSeconds * rate);
        _thrown = Near(_thrown, thrown, 9f);
        _bent = Near(_bent, bent, 3.5f);
        if (stagger is SoldierStagger hit)
        {
            _push = _fresh ? hit.Push : Vector2.Lerp(_push, hit.Push, MathF.Min(1f, deltaSeconds * 14f));
        }
    }

    // The hips stay with the feet, the waist takes up the rest of the turn, and the back bends to the target.
    private void TurnUpperBody(float yaw, float swing)
    {
        float hip = SoldierMovement.Wrap(_movement.FeetYaw - yaw);
        float raise = _movement.Raise;
        // Keep the resting spine over the level pelvis without flattening the walking motion.
        float standing = _movement.Standing;
        // The run take folds the chest over the rifle. Keep the forward drive at the hips.
        float upright = (standing * 0.06f) - (0.145f * _movement.Running);
        // A hit throws the upper body back for a moment.
        float nod = (_pitch * raise) - (0.05f * _kick) - (0.42f * _flinch * _flinch)
            + (ThrowRadians * _thrown * _push.Y) + (BendRadians * _bent);
        float lean = -ThrowRadians * _thrown * _push.X;
        _pose.Hips = Vector3.Transform(_pose.Hips, Quaternion.CreateFromAxisAngle(Vector3.UnitY, hip));
        for (int i = 0; i < _pose.Turns.Length; i++)
        {
            (float turn, float tilt) = i switch
            {
                0 or >= SoldierPose.LeftUpLeg => (1f, 0f),
                SoldierPose.Spine => (0.66f, 0.2f),
                SoldierPose.Spine1 => (0.33f, 0.5f),
                _ => (0f, 1f)
            };
            float back = i is >= SoldierPose.Spine and < SoldierPose.Neck ? upright : 0f;
            _pose.Turns[i] = Quaternion.CreateFromAxisAngle(Vector3.UnitY, hip * turn)
                * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, lean * tilt)
                * Quaternion.CreateFromAxisAngle(Vector3.UnitX, (nod * tilt) + back) * _pose.Turns[i];
        }

        if (Unarmed)
        {
            // The rifle take keeps the left shoulder forward. Free shoulders counter the stride.
            Vector3 across = Vector3.Transform(Vector3.UnitX, _pose.Turns[SoldierPose.Chest]);
            float unwind = MathF.Atan2(across.Z, across.X) + (0.6f * swing);
            for (int i = SoldierPose.Spine; i <= SoldierPose.Chest; i++)
            {
                _pose.Turns[i] = Quaternion.CreateFromAxisAngle(Vector3.UnitY, unwind * i / SoldierPose.Chest) * _pose.Turns[i];
            }
            Quaternion shoulders = Quaternion.CreateFromAxisAngle(Vector3.UnitY, unwind);
            _pose.Turns[SoldierPose.LeftShoulder] = shoulders * _pose.Turns[SoldierPose.LeftShoulder];
            _pose.Turns[SoldierPose.RightShoulder] = shoulders * _pose.Turns[SoldierPose.RightShoulder];
        }

        // Level the pelvis at ease. Preserve the asymmetric stance behind the sights.
        _pose.Turns[0] = Quaternion.Slerp(_pose.Turns[0], Quaternion.CreateFromAxisAngle(Vector3.UnitY, hip),
            standing * (1f - raise));

        // The recording tips an ear to the stock even at rest. Keep only a slight cant when aiming.
        Quaternion level = Quaternion.CreateFromYawPitchRoll(0f, nod, CantRadians * raise);
        Quaternion bent = Quaternion.CreateFromYawPitchRoll(0f, nod + (CheekRadians * raise), CantRadians * raise);
        ref Quaternion neck = ref _pose.Turns[SoldierPose.Neck];
        ref Quaternion head = ref _pose.Turns[SoldierPose.Head];
        float steady = float.Lerp(0.65f * (1f - _movement.Low) + (0.35f * standing) + (0.3f * _movement.Running), 1f, raise);
        if (Unarmed) steady = MathF.Max(steady, 0.85f);
        neck = Quaternion.Slerp(neck, bent, steady * 0.8f);
        head = Quaternion.Slerp(head, level, steady);
        _pose.Turns[SoldierPose.RightShoulder] = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -0.4f * raise)
            * _pose.Turns[SoldierPose.RightShoulder];
    }

    /// <summary>The rifle goes down, the left hand takes the magazine out and a full one in, and both come back.</summary>
    private void FollowReload(float left, float deltaSeconds)
    {
        float part = left > 0f ? MathF.Max(0f, 0.9f - (left / ReloadSeconds)) : 0f;
        float most = _fresh ? float.MaxValue : deltaSeconds * ReloadBlendPerSecond;
        float Near(float now, float to) => now + Math.Clamp(to - now, -most, most);
        _lower = Near(_lower, SoldierMovement.Smooth(part, 0f, 0.22f) - SoldierMovement.Smooth(part, 0.62f, 0.9f));
        _grab = Near(_grab, SoldierMovement.Smooth(part, 0f, 0.18f) - SoldierMovement.Smooth(part, 0.66f, 0.9f));
        _pull = Near(_pull, SoldierMovement.Smooth(part, 0.22f, 0.38f) - SoldierMovement.Smooth(part, 0.46f, 0.62f));

        // The hand lets go, swings out below the rifle, and then moves with the magazine.
        BoneTransform rest = _leftArm.WristAtRest;
        Vector3 aside = (new Vector3(-0.12f, -0.2f, 0f) * _grab * (1f - _grab)) - new Vector3(0f, MagazineDrop * _pull * RifleScale * _grab, 0f);
        _leftArm.WristOnRifle = _grab <= 0f ? rest : new BoneTransform(
            Vector3.Lerp(rest.Translation, _wristOnMagazine.Translation, _grab) + aside,
            Quaternion.Slerp(rest.Rotation, _wristOnMagazine.Rotation, _grab),
            rest.Scale);
        _leftArm.Hand.Close(_grab < 0.03f ? _leftFingers : _grab < 0.8f ? _openFingers : _magazineFingers, _local,
            MathF.Min(1f, deltaSeconds * 14f));
    }

    private void TurnHead(in SoldierMotion motion, float deltaSeconds)
    {
        float amount = 0f;
        if (motion.LookAt is Vector3 target)
        {
            Vector3 head = _fresh ? new Vector3(0f, 1.6f, 0f) : _global[_places[SoldierPose.Head]].Translation;
            Vector3 to = ToOwnSpace(target, motion) - head;
            float yaw = MathF.Atan2(to.X, to.Z);
            if (MathF.Abs(yaw) < LookGiveUp)
            {
                // Behind the sights the eyes belong to the target of the rifle.
                amount = 1f - _movement.Raise;
                float pitch = -MathF.Atan2(to.Y, new Vector2(to.X, to.Z).Length());
                float follow = _fresh || _lookAmount < 0.01f ? 1f : MathF.Min(1f, deltaSeconds * 7f);
                _lookYaw += (Math.Clamp(yaw, -LookYawLimit, LookYawLimit) - _lookYaw) * follow;
                _lookPitch += (Math.Clamp(pitch, -LookPitchLimit, LookPitchLimit) - _lookPitch) * follow;
            }
        }

        _lookAmount += (amount - _lookAmount) * (_fresh ? 1f : MathF.Min(1f, deltaSeconds * 4f));
        // The back comes round with the head, and with it the arms and what they carry.
        float back = Math.Clamp(SoldierMovement.Wrap(_lookYaw - ChestYaw) * LookFromBack, -BackYawLimit, BackYawLimit) * _lookAmount;
        for (int i = SoldierPose.Spine; i < SoldierPose.LeftUpLeg; i++)
        {
            float part = Math.Min(i, SoldierPose.Chest) / (float)SoldierPose.Chest;
            _pose.Turns[i] = Quaternion.CreateFromAxisAngle(Vector3.UnitY, back * part) * _pose.Turns[i];
        }

        float neckYaw = SoldierMovement.Wrap(_lookYaw - ChestYaw);
        float seenYaw = ChestYaw + Math.Clamp(neckYaw, -NeckYawLimit, NeckYawLimit);
        Quaternion Look(float part) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, seenYaw * part)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, _lookPitch * part);
        ref Quaternion neck = ref _pose.Turns[SoldierPose.Neck];
        neck = Quaternion.Slerp(neck, Look(0.45f) * neck, _lookAmount);
        ref Quaternion face = ref _pose.Turns[SoldierPose.Head];
        face = Quaternion.Slerp(face, Look(1f), _lookAmount);
    }

    /// <summary>Goes down for good, with the rifle still in the right hand.</summary>
    private void Fall(in SoldierMotion motion, SoldierFall fall, float deltaSeconds, Func<Vector2, float> groundHeight)
    {
        MovementClips.Clip clip = _clips.Death(fall.Death);
        _leftArm.Hand.Close(_relaxed, _local, MathF.Min(1f, deltaSeconds * 6f));
        _pull = MathF.Max(0f, _pull - (deltaSeconds * ReloadBlendPerSecond));

        // It starts from what was really seen.
        float recorded = SoldierMovement.Smooth(fall.Seconds, 0f, 0.25f);
        _mix.Clear();
        _mix.Add(clip, fall.Seconds * DeathSpeed / clip.Seconds, 1f);
        _mix.WriteTo(_pose);
        Stepped = _pose.Hips.Y < 0.42f && _lastHipHeight >= 0.42f;
        _lastHipHeight = _pose.Hips.Y;
        _pose.Hips *= new Vector3(fall.Room, 1f, fall.Room);
        Vector3 body = motion.Position + Vector3.Transform(_pose.Hips, Heading(motion));
        float rise = Math.Clamp(groundHeight(Flat(body)) - motion.Position.Y, -0.6f, 0.6f);
        _mix.Clear();
        _mix.Add(_last, 1f - recorded);
        _mix.Add(_pose, recorded);
        _mix.WriteTo(_pose);

        Wear(rise * recorded);
        // The recording starts with a jolt that would lift a soldier in this much kit off the ground.
        float sole = MathF.Min(_global[_legs[0].End].Translation.Y, _global[_legs[1].End].Translation.Y) - (rise * recorded) - 0.13f;
        if (_pose.Hips.Y > 0.6f && sole > 0f)
        {
            Wear((rise * recorded) - sole);
        }

        if (!Unarmed) Rifle = _global[_rightArm.Limb.End] * _rifleInHand;
    }

    private void RememberForFall()
    {
        if (!Unarmed) _rifleInHand = _global[_rightArm.Limb.End].Inverse() * Rifle;
        _last.Hips = _rootOffset - ModelOffset + new Vector3(0f, RestHipsHeight, 0f);
        for (int i = 0; i < _places.Length; i++)
        {
            _last.Turns[i] = _global[_places[i]].Rotation;
        }
    }

    private static Vector2 Flat(Vector3 point) => new(point.X, point.Z);

    private static Quaternion Heading(in SoldierMotion motion) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, motion.YawRadians);

    private static Vector3 ToOwnSpace(Vector3 point, in SoldierMotion motion) =>
        Vector3.Transform(point - motion.Position, Quaternion.Inverse(Heading(motion)));

    private void PlaceRoot(Vector3 offset)
    {
        _rootOffset = offset;
        _local[_root] = new BoneTransform(offset, Quaternion.Identity, 1f) * _skeleton.Rest[_root];
    }

    /// <summary>Puts the current pose on the skeleton, <paramref name="rise"/> above the ground.</summary>
    private void Wear(float rise)
    {
        PlaceRoot(ModelOffset + _pose.Hips + new Vector3(0f, rise - RestHipsHeight, 0f));
        for (int i = 0; i < _places.Length; i++)
        {
            Quaternion above = _poseParents[i] < 0 ? _aboveHips : _pose.Turns[_poseParents[i]];
            Turn(_places[i], Quaternion.Inverse(above) * _pose.Turns[i]);
        }

        _skeleton.Spread(_local, _global);
    }

    private void Turn(int bone, Quaternion rotation) =>
        _local[bone] = _local[bone] with { Rotation = Quaternion.Normalize(rotation) };

    private void PlantFeet(in SoldierMotion motion, float deltaSeconds, Func<Vector2, float> groundHeight)
    {
        Quaternion heading = Heading(motion);
        // In a turn on the spot the feet go straight to where it ends.
        Quaternion ahead = _movement.Round > 0f
            ? Quaternion.CreateFromAxisAngle(Vector3.UnitY, SoldierMovement.Wrap(motion.YawRadians - _movement.FeetYaw))
            : Quaternion.Identity;
        Span<Vector3> places = stackalloc Vector3[2];
        Span<Quaternion> turns = stackalloc Quaternion[2];
        Span<Vector3> knees = stackalloc Vector3[2];
        Span<float> rises = stackalloc float[2];
        float atEase = _movement.Standing * (1f - _movement.Raise);
        Quaternion feetYaw = Quaternion.CreateFromAxisAngle(Vector3.UnitY, _movement.FeetYaw - motion.YawRadians);
        var way = new Vector3(_movement.Velocity.X, 0f, _movement.Velocity.Y);
        // Fades out with the speed, where there is no direction to shorten along.
        Vector3 shorter = way * (1f - _movement.Stride) * _movement.Pace / (way.LengthSquared() + 0.05f);
        for (int i = 0; i < 2; i++)
        {
            Limb leg = _legs[i];
            Vector3 hip = _global[leg.Upper].Translation;
            Vector3 foot = _global[leg.End].Translation;
            // Bring the boots under the hips before planting, so the foot solver still owns contact.
            float side = i == 0 ? 1f : -1f;
            Vector3 relaxed = Vector3.Transform(new Vector3(side * 0.135f, foot.Y, side * 0.04f), feetYaw);
            Vector3 target = Vector3.Lerp(foot, relaxed, atEase);
            target -= shorter * Vector3.Dot(target, way);
            places[i] = motion.Position + Vector3.Transform(target, ahead * heading);
            rises[i] = Math.Clamp(groundHeight(Flat(places[i])) - motion.Position.Y, -FootReachMeters, FootReachMeters);
            // Standing or kneeling, the heel or the toes touch the ground; the recording holds some feet above it.
            float toe = _global[_places[SoldierPose.LeftToe + (i * SoldierPose.BonesPerLeg)]].Translation.Y;
            float gap = MathF.Min(foot.Y - AnkleHeight, toe - ToeHeight) * (1f - _movement.Pace);
            places[i].Y += rises[i] - gap;
            turns[i] = Quaternion.Normalize(ahead * heading * _pose.Turns[SoldierPose.LeftFoot + (i * SoldierPose.BonesPerLeg)]);
            knees[i] = _global[leg.Lower].Translation - ((hip + foot) / 2f);
        }

        _feet.Update(places, turns, _movement, deltaSeconds, _fresh);
        Span<Vector3> goals = [ToOwnSpace(_feet.Place(0), motion), ToOwnSpace(_feet.Place(1), motion)];

        // The body comes down until both legs reach their ground. Someone kneeling comes up a little to step round.
        // Let the pelvis rise at rest within the reach of both legs.
        float body = (0.04f * _movement.Standing) + MathF.Min(0f, MathF.Min(rises[0], rises[1]))
            + (0.12f * _movement.Low * MathF.Max(0f, MathF.Sin(MathF.PI * _movement.Round)));
        float highest = float.MaxValue;
        for (int i = 0; i < 2; i++)
        {
            Limb leg = _legs[i];
            Vector3 hip = _global[leg.Upper].Translation;
            // Leave a small bend even at ease so the knee pole remains stable.
            float length = leg.UpperLength + leg.LowerLength - float.Lerp(0.004f, 0.0015f, atEase);
            float flat = Vector2.DistanceSquared(Flat(hip), Flat(goals[i]));
            highest = MathF.Min(highest, goals[i].Y + MathF.Sqrt(MathF.Max(0f, (length * length) - flat)) - hip.Y);
        }

        float spare = MathF.Max(0f, highest - body);
        body += Uprightness * _movement.Pace * (1f - _movement.Low) * spare * spare / (spare + KneeBendMeters);
        body = MathF.Min(body, highest) - (KneesGiveMeters * _bent * (1f - _movement.Low));

        // The knee somebody kneels on lies on the ground, not in it. Lifting one moves the other, so go round twice.
        for (int i = 0; i < 4; i++)
        {
            Limb leg = _legs[i % 2];
            Vector3 hip = _global[leg.Upper].Translation + new Vector3(0f, body, 0f);
            float knee = LimbSolver.Bend(hip, goals[i % 2], leg.UpperLength, leg.LowerLength, knees[i % 2]).Middle.Y;
            body += MathF.Max(0f, rises[i % 2] + KneeHeight - knee) * _movement.Low;
        }

        Wear(body);
        for (int i = 0; i < 2; i++)
        {
            Quaternion toShin = Reach(_legs[i], goals[i], knees[i]);
            Turn(_legs[i].End, toShin * Quaternion.Inverse(heading) * _feet.Turn(i));
            // The planted boot is filtered, but its recorded toe flex can reverse in one frame.
            if (!_fresh)
            {
                int toe = SoldierPose.LeftToe + (i * SoldierPose.BonesPerLeg);
                Quaternion previous = Quaternion.Inverse(_last.Turns[toe - 1]) * _last.Turns[toe];
                Turn(_places[toe], Quaternion.Slerp(previous, _local[_places[toe]].Rotation, 1f - MathF.Exp(-30f * deltaSeconds)));
            }
        }
    }

    private void SwingArm(Arm arm, float swing)
    {
        Limb limb = arm.Limb;
        Vector3 hips = _global[_places[0]].Translation;
        float side = arm.Side;
        // Clear the pouches and the raised knee. Let the wrist follow the forearm.
        Vector3 goal = new(hips.X + (side * (0.28f + (0.04f * _movement.Low))),
            hips.Y - 0.05f + (0.4f * MathF.Abs(swing)) + (0.12f * _movement.Low),
            0.06f - (side * swing) + (0.16f * _movement.Low));
        Vector3 pole = new(side * 0.25f, 0f, -1f);
        Vector3 shoulder = _global[limb.Upper].Translation;
        if (side < 0f && _gesture > 0.001f)
        {
            // An open hand before the body that stresses the words.
            var before = new Vector3(shoulder.X + 0.03f + (0.03f * MathF.Sin(_gestured * 2.1f)), shoulder.Y - 0.3f + (0.035f * MathF.Sin(_gestured * 5.3f)), shoulder.Z + 0.36f);
            goal = Vector3.Lerp(goal, before, _gesture) + new Vector3(0f, 0f, 0.1f * MathF.Sin(MathF.PI * _gesture));
            pole = Vector3.Lerp(pole, new Vector3(side * 0.45f, -1f, -0.35f), _gesture);
        }

        (Vector3 elbow, Vector3 wrist) = LimbSolver.Bend(shoulder, goal, limb.UpperLength, limb.LowerLength, pole);
        Vector3 along = wrist - elbow;
        Quaternion palm = LimbSolver.Frame(along, Vector3.Cross(along, new Vector3(-side, 0f, -0.35f)))
            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2f);
        Quaternion turn = arm.Hand.WristFor(new BoneTransform(wrist, palm, 1f)).Rotation;
        PlaceWrist(arm, goal, turn, pole);
    }

    private void HoldRifle(float deltaSeconds)
    {
        Vector3 leftHand = _global[_leftArm.Limb.End].Translation;
        Vector3 rightHand = _global[_rightArm.Limb.End].Translation;
        Vector3 leftElbow = _global[_leftArm.Limb.Lower].Translation - _global[_leftArm.Limb.Upper].Translation;
        Vector3 rightElbow = _global[_rightArm.Limb.Lower].Translation - _global[_rightArm.Limb.Upper].Translation;
        BoneTransform onLeft = _leftArm.WristOnRifle;
        BoneTransform onRight = _rightArm.WristOnRifle;

        // The rifle lies in the recorded hands. The recorded rifle is shorter; ours points further ahead and down,
        // or the left wrist would be bent double.
        Quaternion carried = LimbSolver.Frame(leftHand - rightHand, Vector3.UnitY)
            * Quaternion.Inverse(LimbSolver.Frame(onLeft.Translation - onRight.Translation, Vector3.UnitY));
        Quaternion ready = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI + 0.1f)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.12f);
        carried = Quaternion.Slerp(carried, ready, 0.35f);
        // The recorded wrists lift the muzzle to the horizon on the run.
        carried = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.14f * _movement.Running) * carried;
        // Whoever neither runs nor loads lets it hang from the shoulder, ready to come up.
        // It turns with the chest, or the hands could not follow it.
        float ease = (1f - _movement.Running) * (1f - _lower);
        Vector3 rightJoint = _global[_rightArm.Limb.Upper].Translation;
        Vector3 across = _global[_leftArm.Limb.Upper].Translation - rightJoint;
        float chest = MathF.Atan2(-across.Z, across.X);
        carried = Quaternion.Slerp(carried, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI + chest + EaseYaw)
            * Quaternion.CreateFromAxisAngle(Vector3.UnitX, -EasePitch), ease);

        // On target it points exactly where they aim, up at the eye, with the stock in the shoulder.
        Quaternion aimed = Quaternion.CreateFromAxisAngle(Vector3.UnitX, _pitch - (0.25f * _flinch * _flinch))
            * Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        Quaternion rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, (-0.32f * _lower) - (0.085f * _kick))
            * Quaternion.Slerp(carried, aimed, _movement.Raise) * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -0.32f * _lower);
        float rest = (1f - _movement.Low) * (1f - _lower);
        Vector3 carry = rightHand + new Vector3(0.12f, 0.01f - (0.075f * rest), 0.055f) - Vector3.Transform(onRight.Translation, rotation);
        Vector3 head = _global[_places[SoldierPose.Head]].Translation;
        var shoulder = new Vector3(head.X - 0.045f, head.Y, rightJoint.Z + StockAheadMeters);
        Vector3 stock = Vector3.Transform(_stockEnd * RifleScale, rotation);
        Vector3 sighted = shoulder - stock;
        Vector3 hanging = rightJoint + (new Vector3(MathF.Sin(chest), 0f, MathF.Cos(chest)) * StockAheadMeters) - stock;
        carry = Vector3.Lerp(carry, hanging, ease);
        Vector3 place = Vector3.Lerp(carry, sighted, _movement.Raise) - new Vector3(0f, 0.1f * _lower, 0.04f * _kick);

        // It comes to where both hands reach it, the right one first.
        for (int i = 0; i < 5; i++)
        {
            Arm arm = i % 2 == 0 ? _rightArm : _leftArm;
            Vector3 to = place + Vector3.Transform(arm.WristOnRifle.Translation, rotation) - _global[arm.Limb.Upper].Translation;
            float longest = arm.Limb.UpperLength + arm.Limb.LowerLength - 0.004f;
            float distance = to.Length();
            if (distance > longest)
            {
                place -= to * (1f - (longest / distance));
            }
        }

        Rifle = new BoneTransform(place, rotation, RifleScale);
        PlaceHand(_rightArm, rightElbow, deltaSeconds);
        PlaceHand(_leftArm, leftElbow, deltaSeconds);
    }

    private Vector3 WristGoal(Arm arm) =>
        Rifle.Translation + Vector3.Transform(arm.WristOnRifle.Translation, Rifle.Rotation);

    private float GripError(Arm arm) => Vector3.Distance(WristGoal(arm), _global[arm.Limb.End].Translation);

    private void PlaceHand(Arm arm, Vector3 recordedElbow, float deltaSeconds)
    {
        Limb limb = arm.Limb;
        Vector3 goal = WristGoal(arm);
        Quaternion goalTurn = Rifle.Rotation * arm.WristOnRifle.Rotation;
        Vector3 shoulder = _global[limb.Upper].Translation;
        Vector3 axis = Vector3.Normalize(goal - shoulder);

        // The elbow goes between where it was recorded and right behind the hand.
        Vector3 behind = goal - (arm.Hand.Pointing(goalTurn) * limb.LowerLength) - shoulder;
        Vector3 pole = (SafeNormalize(LimbSolver.Reject(recordedElbow, axis)) * 0.7f)
            + (SafeNormalize(LimbSolver.Reject(behind, axis)) * 0.53f) + new Vector3(arm.Side * 0.8f, -1.36f, 0f);
        pole = SafeNormalize(LimbSolver.Reject(pole, axis));
        arm.Pole = _fresh ? pole : Vector3.Lerp(arm.Pole, pole, MathF.Min(1f, deltaSeconds * 14f));

        PlaceWrist(arm, goal, goalTurn, arm.Pole);
    }

    private void PlaceWrist(Arm arm, Vector3 goal, Quaternion goalTurn, Vector3 pole)
    {
        Limb limb = arm.Limb;
        Quaternion toForearm = Reach(limb, goal, pole);
        Quaternion own = Quaternion.Normalize(toForearm * goalTurn);

        // Half of the turn of the hand is the forearm's, or the skin of the wrist would be wrung.
        Vector3 along = Vector3.Normalize(_skeleton.Rest[limb.End].Translation);
        float turn = LimbSolver.Twist(own * Quaternion.Inverse(_skeleton.Rest[limb.End].Rotation), along);
        if (!_fresh)
        {
            turn += MathF.Tau * MathF.Round((arm.ForearmTurn - turn) / MathF.Tau);
        }

        arm.ForearmTurn = turn;
        Quaternion half = Quaternion.CreateFromAxisAngle(along, turn * 0.5f);
        Turn(limb.Lower, _local[limb.Lower].Rotation * half);
        Turn(limb.End, Quaternion.Inverse(half) * own);
        if (arm.ElbowPad >= 0)
        {
            // The pad must not turn with the forearm.
            _local[arm.ElbowPad] = new BoneTransform(Vector3.Zero, Quaternion.Inverse(half), 1f) * _skeleton.Rest[arm.ElbowPad];
        }
    }

    /// <summary>Bends a limb so that its end reaches the goal. Returns the turn from model space into its lower part.</summary>
    private Quaternion Reach(Limb limb, Vector3 goal, Vector3 pole)
    {
        BoneTransform parent = _global[_skeleton.Parents[limb.Upper]];
        Vector3 root = parent.Apply(_local[limb.Upper].Translation);
        (Vector3 middle, Vector3 end) = LimbSolver.Bend(root, goal, limb.UpperLength, limb.LowerLength, pole);
        Quaternion toParent = Quaternion.Inverse(parent.Rotation);
        toParent = Point(limb.Upper, limb.Lower, middle - root, toParent);
        return Point(limb.Lower, limb.End, end - middle, toParent);
    }

    private Quaternion Point(int bone, int next, Vector3 direction, Quaternion toParent)
    {
        Quaternion rest = _skeleton.Rest[bone].Rotation;
        Vector3 from = Vector3.Transform(Vector3.Normalize(_skeleton.Rest[next].Translation), rest);
        Vector3 to = Vector3.Normalize(Vector3.Transform(direction, toParent));
        Quaternion now = Quaternion.Normalize(LimbSolver.RotationBetween(from, to) * rest);
        Turn(bone, now);
        return Quaternion.Normalize(Quaternion.Inverse(now) * toParent);
    }

    private static Vector3 SafeNormalize(Vector3 vector) =>
        vector.LengthSquared() > 1e-10f ? Vector3.Normalize(vector) : Vector3.Zero;
}
