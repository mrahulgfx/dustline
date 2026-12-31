using System.Numerics;
using Dustline.Engine.Animation;
using Dustline.Engine.Rendering;
using Dustline.Engine.Resources.Models;
using Dustline.Game.Characters.Hands;
using static Dustline.Game.Weapons.WeaponMath;

namespace Dustline.Game.Weapons;

/// <summary>The gun and the arms the player sees: turns the workings of a weapon into matrices for the renderer.</summary>
public sealed class FirstPersonWeapon
{
    // How far a shot throws the bolt back, in units.
    private const float BoltTravel = 0.024f;

    private readonly Skeleton _skeleton;
    private readonly WeaponDefinition _definition;
    private readonly WeaponPose _pose = new();
    private readonly BoneTransform[] _local;
    private readonly BoneTransform[] _global;
    private readonly FirstPersonArm _left;
    private readonly FirstPersonArm _right;
    private readonly HandHold _leftHold;
    private readonly HandHold _rightHold;
    private readonly HandHold _magazineHold;
    private readonly HandHold _boltHold;
    private readonly FingerAngles _open;
    private readonly Vector3 _magazinePivot;
    private readonly Vector3 _muzzle;
    private readonly DynamicModel _arms;
    private readonly DynamicModel _body;
    private readonly DynamicModel _bolt;
    private readonly DynamicModel _magazine;
    private float _trigger;

    /// <param name="model">The whole first-person model, arms and gun.</param>
    /// <param name="definition">Data of the same gun.</param>
    /// <param name="firstModelIndex">Where the parts returned by <see cref="SplitModel"/> begin in the renderer's list.</param>
    public FirstPersonWeapon(LoadedModelAsset model, WeaponDefinition definition, int firstModelIndex)
    {
        _definition = definition;
        _skeleton = model.Skeleton ?? throw new ArgumentException("A first-person model needs its nodes.", nameof(model));
        _local = [.. _skeleton.Rest];
        _global = new BoneTransform[_local.Length];
        _skeleton.Spread(_local, _global);
        _left = new FirstPersonArm(_skeleton, _global, isLeft: true);
        _right = new FirstPersonArm(_skeleton, _global, isLeft: false);

        HandHold Hold(string node, float[][] fingers, float[] offset)
        {
            BoneTransform at = PalmOffset.Apply(_global[_skeleton.Find(node)], offset);
            return new HandHold(at.Translation, at.Rotation, FingerAngles.From(fingers));
        }

        _leftHold = Hold("Grip_L", definition.LeftFingers, definition.LeftOffset);
        _rightHold = Hold("Grip_R", definition.RightFingers, definition.RightOffset);
        _magazineHold = Hold("ReloadTarget", definition.MagazineFingers, definition.MagazineOffset);
        _open = FingerAngles.From(definition.OpenFingers);
        _boltHold = _left.Hook(new Vector3(definition.BoltCatch[0]), new Vector3(definition.BoltCatch[1]),
            new Vector3(definition.BoltCatch[2]), FingerAngles.From(definition.RelaxedFingers));
        _magazinePivot = _global[_skeleton.Find("Magazine")].Translation;
        _muzzle = _global[_skeleton.Find("Muzzle")].Translation;

        DynamicModel Part(int offset, int matrices) =>
            new(firstModelIndex + offset, new Matrix4x4[matrices]) { RadiusMeters = 2f, IsViewModel = true };
        _arms = Part(0, _skeleton.Joints.Length);
        _body = Part(1, 1);
        _bolt = Part(2, 1);
        _magazine = Part(3, 1);
        Models = [_arms, _body, _bolt, _magazine];
    }

    /// <summary>What the renderer draws in front of everything else.</summary>
    public IReadOnlyList<DynamicModel> Models { get; }

    /// <summary>The muzzle seen from the eye, in meters.</summary>
    public Vector3 MuzzleFromEye { get; private set; }

    /// <summary>Distance from each palm to where it belongs, left first, in meters.</summary>
    public (float Left, float Right) GripErrors { get; private set; }

    /// <summary>The gun's own space seen from the eye, in units.</summary>
    public BoneTransform GunFromEye { get; private set; }

    /// <summary>Shoulder, elbow and wrist of an arm in the world, for the editor.</summary>
    public (Vector3 Shoulder, Vector3 Elbow, Vector3 Wrist) ArmJoints(bool isLeft)
    {
        string side = isLeft ? "L" : "R";
        Vector3 At(string bone) => Vector3.Transform(_global[_skeleton.Find($"{bone}_{side}")].Translation, _body.Matrices[0]);
        return (At("UpArm"), At("Forearm"), At("Hand"));
    }

    /// <summary>Splits the model into what moves by itself: arms, body, bolt and magazine.</summary>
    public static IReadOnlyList<LoadedModelAsset> SplitModel(LoadedModelAsset model)
    {
        LoadedModelAsset Take(string name, Func<ModelPrimitivePart, bool> include) => new(
            $"{model.AssetPath}_{name}",
            [new ModelLodLevel(0, [.. model.LodLevels[0].Parts.Where(include)])],
            model.LocalBounds,
            model.EmbeddedTextures);

        static bool IsArms(ModelPrimitivePart part) => part.Influences.Length > 0;
        static bool IsBolt(ModelPrimitivePart part) => part.Name.Contains("_slide_", StringComparison.Ordinal);
        static bool IsMagazine(ModelPrimitivePart part) => part.Name.Contains("_magazine_", StringComparison.Ordinal);
        return
        [
            Take("arms", IsArms),
            Take("body", part => !IsArms(part) && !IsBolt(part) && !IsMagazine(part)),
            Take("bolt", IsBolt),
            Take("magazine", IsMagazine)
        ];
    }

    /// <summary>Poses gun and arms for this step.</summary>
    /// <param name="weapon">The workings of the gun.</param>
    /// <param name="deltaSeconds">Length of the step.</param>
    /// <param name="eyeToWorld">Takes a point seen from the eye, in meters, to the world.</param>
    public void Update(PlayerWeapon weapon, float deltaSeconds, in Matrix4x4 eyeToWorld)
    {
        var reload = new ReloadMotion(weapon.ReloadPart, weapon.IsDry);
        GunFromEye = _pose.Update(weapon, reload, deltaSeconds);
        MuzzleFromEye = GunFromEye.Apply(_muzzle) * WeaponDefinition.MetersPerUnit;

        (HandHold left, float atHome) = reload.LeftHand(_leftHold, _magazineHold, _boltHold, _open, _magazinePivot, _definition.MagazineTip);
        float lift = reload.Lift;
        _left.Solve(left, MathF.Max(1f - atHome, lift), _local);

        // The forefinger squeezes with every shot and rests in between.
        HandHold right = _rightHold;
        _trigger += (Ramp(weapon.Recoil, 0f, 0.5f) - _trigger) * Ease(45f, deltaSeconds);
        const int forefinger = FingerAngles.AnglesPerFinger;
        FingerAngles fingers = right.Fingers;
        fingers[forefinger + 1] += (9f * _trigger) - 4f;
        fingers[forefinger + 2] += (7f * _trigger) - 3f;
        right.Fingers = fingers;
        _right.Solve(right, lift, _local);
        GripErrors = (Vector3.Distance(_left.Palm.Translation, left.Place) * WeaponDefinition.MetersPerUnit,
            Vector3.Distance(_right.Palm.Translation, right.Place) * WeaponDefinition.MetersPerUnit);

        Matrix4x4 gunToWorld = GunFromEye.ToMatrix() * Matrix4x4.CreateScale(WeaponDefinition.MetersPerUnit) * eyeToWorld;
        _skeleton.Spread(_local, _global);
        _skeleton.WritePalette(_global, gunToWorld, _arms.Matrices);
        _body.Matrices[0] = gunToWorld;
        _bolt.Matrices[0] = Matrix4x4.CreateTranslation(0f, 0f, BoltTravel * weapon.Recoil) * gunToWorld;

        (Vector3 move, Quaternion tip) = reload.Magazine(_definition.MagazineTip);
        _magazine.Matrices[0] = Matrix4x4.CreateTranslation(-_magazinePivot) * Matrix4x4.CreateFromQuaternion(tip)
            * Matrix4x4.CreateTranslation(_magazinePivot + move) * gunToWorld;
        Vector3 eye = eyeToWorld.Translation;
        for (int i = 0; i < Models.Count; i++)
        {
            Models[i].Centre = eye;
        }
    }
}
