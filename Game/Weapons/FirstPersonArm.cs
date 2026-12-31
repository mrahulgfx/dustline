using System.Numerics;
using Dustline.Engine.Animation;
using Dustline.Game.Characters.Hands;
using static Dustline.Game.Weapons.WeaponMath;

namespace Dustline.Game.Weapons;

/// <summary>
/// One of the player's own arms: bends it so that the palm lies where it should, spreads the twist of the hand along
/// the sleeve, and closes the fingers. Works in the gun's own space.
/// </summary>
/// <remarks>Ported from <c>GameInRust/native/src/arms.rs</c>, whose numbers fit these arms.</remarks>
internal sealed class FirstPersonArm
{
    // How far the gun rolls over in a reload, which would lift the elbow into the eye.
    private const float RifleRollRadians = 0.4f;
    private const float PistolRollRadians = 0.6f;

    private static readonly int[] FirstFingerBone = [20, 5, 9, 13, 17];

    // The hand the finger angles are measured from: for each finger the turn of the bone in the palm it hangs from, and
    // of its own three. The guns' models all hold their hands differently, so the calibration needs one that is fixed.
    private static readonly float[][] LeftShape =
    [
        [0f, 0f, 0f, 1f, -0.5531f, 0.6086f, -0.0593f, 0.5658f, -0.4403f, -0.0418f, -0.0875f, 0.8926f, -0.363f, -0.082f, -0.242f, 0.8961f],
        [-0.1343f, 0.0198f, -0.0779f, 0.9877f, 0.6085f, -0.1224f, 0.2504f, 0.7431f, 0.3721f, 0.0301f, 0.0672f, 0.9253f, 0.0035f, -0.0026f, 0.2194f, 0.9756f],
        [-0.0457f, -0.0123f, -0.0166f, 0.9987f, 0.1515f, -0.2594f, 0.1426f, 0.9431f, 0.3779f, 0.1076f, 0.2228f, 0.8922f, 0.3678f, 0.138f, 0.2623f, 0.8814f],
        [0.033f, -0.005f, 0.0305f, 0.999f, 0.0039f, -0.235f, 0.2541f, 0.9382f, -0.1823f, -0.1075f, 0.4253f, 0.88f, -0.2367f, -0.1728f, -0.1048f, 0.9503f],
        [0.0821f, 0.5082f, 0.1191f, 0.849f, -0.309f, -0.6881f, 0.3033f, 0.5823f, 0.0247f, -0.0058f, 0.5019f, 0.8645f, -0.0647f, -0.0038f, 0.3642f, 0.9291f]
    ];

    private static readonly float[][] RightShape =
    [
        [0f, 0f, 0f, 1f, -0.3684f, -0.8331f, 0.1619f, 0.3794f, -0.4008f, 0.1923f, 0.1927f, 0.8748f, -0.3965f, -0.0823f, 0.1852f, 0.8954f],
        [-0.1343f, -0.0198f, 0.0779f, 0.9877f, 0.106f, 0.1317f, -0.1456f, 0.9748f, -0.0103f, -0.0019f, -0.0613f, 0.9981f, 0.0031f, 0.003f, -0.3504f, 0.9366f],
        [-0.025f, 0.036f, 0.0538f, 0.9976f, 0.1045f, 0.1709f, -0.3585f, 0.9118f, -0.4863f, 0.2171f, -0.3572f, 0.7673f, 0.3059f, -0.0536f, -0.0965f, 0.9457f],
        [0.0593f, 0.0562f, 0.0024f, 0.9967f, -0.0035f, 0.1744f, -0.3094f, 0.9348f, 0.2739f, -0.1334f, -0.4654f, 0.831f, -0.2825f, 0.032f, -0.1524f, 0.9465f],
        [0.157f, 0.0877f, -0.0272f, 0.9833f, -0.111f, 0.2171f, -0.3178f, 0.9163f, 0.0252f, 0.0028f, -0.395f, 0.9183f, 0.0573f, -0.0448f, -0.3864f, 0.9195f]
    ];

    private readonly record struct Bone(int Index, BoneTransform Own, BoneTransform At);

    private readonly bool _isLeft;
    private readonly float _roll;
    // Shoulder and elbow for a pistol that is held up to be loaded: the forearms come from below and not across the picture.
    private readonly (Vector3 Home, Vector3 Pole)? _raised;
    private readonly HandShape _shape;
    private readonly Bone _upper;
    private readonly Bone _fore;
    // The bone that carries the hand, and the hand as seen from it.
    private readonly Bone _wrist;
    private readonly BoneTransform _held;
    private readonly BoneTransform _aboveUpper;
    private readonly BoneTransform _aboveWrist;
    private readonly (Bone Bone, Vector3 Axis, float Share)[] _sleeve;
    private readonly (Bone Bone, Quaternion Turn)[] _palms;
    private readonly Bone[] _fingers = new Bone[FingerAngles.FingerCount * HandShape.JointsPerFinger];
    private readonly BoneTransform[] _roots = new BoneTransform[FingerAngles.FingerCount];
    private readonly Vector3[] _tips = new Vector3[FingerAngles.FingerCount];
    private readonly float _upperLength;
    private readonly float _foreLength;
    // Where the shoulder is, and which way the elbow sticks out from there. The model has both in sight of a player who aims.
    private readonly Vector3 _home;
    private readonly Vector3 _pole;
    private readonly Vector3 _modelledPole;
    private float _twist;

    /// <param name="skeleton">The nodes of a first-person gun.</param>
    /// <param name="global">Each node in the gun's own space as the model was made.</param>
    /// <param name="isLeft">Which arm.</param>
    /// <param name="isPistol">Whether both hands are at the grip, right before the eye.</param>
    public FirstPersonArm(Skeleton skeleton, ReadOnlySpan<BoneTransform> global, bool isLeft, bool isPistol)
    {
        _isLeft = isLeft;
        _roll = isPistol ? PistolRollRadians : RifleRollRadians;
        string side = isLeft ? "L" : "R";
        BoneTransform[] at = global.ToArray();
        Bone Find(string name)
        {
            int index = skeleton.Find(name);
            return new Bone(index, skeleton.Rest[index], at[index]);
        }

        BoneTransform Above(Bone bone) => at[skeleton.Parents[bone.Index]];

        Bone hand = Find($"Hand_{side}");
        _upper = Find($"UpArm_{side}");
        _fore = Find($"Forearm_{side}");
        _wrist = Find($"IK_Hand_Cntrl_{side}");
        _held = _wrist.At.Inverse() * hand.At;
        _aboveUpper = Above(_upper);
        _aboveWrist = Above(_wrist);
        _palms = new (Bone, Quaternion)[FingerAngles.FingerCount - 1];

        var chains = new BoneTransform[FingerAngles.FingerCount, HandShape.JointsPerFinger + 1];
        float[][] shape = isLeft ? LeftShape : RightShape;
        for (int finger = 0; finger < FingerAngles.FingerCount; finger++)
        {
            Quaternion ShapeTurn(int joint) => Quaternion.Normalize(new Quaternion(
                shape[finger][joint * 4], shape[finger][(joint * 4) + 1], shape[finger][(joint * 4) + 2], shape[finger][(joint * 4) + 3]));
            _roots[finger] = BoneTransform.Identity;
            if (finger > 0)
            {
                Bone palm = Find($"Bone_{side}.{finger * 4:000}");
                _palms[finger - 1] = (palm, ShapeTurn(0));
                _roots[finger] = palm.Own with { Rotation = ShapeTurn(0) };
            }

            BoneTransform seen = _roots[finger];
            for (int joint = 0; joint < HandShape.JointsPerFinger; joint++)
            {
                Bone bone = Find($"Bone_{side}.{FirstFingerBone[finger] + joint:000}");
                _fingers[(finger * HandShape.JointsPerFinger) + joint] = bone;
                seen *= bone.Own with { Rotation = ShapeTurn(joint + 1) };
                chains[finger, joint] = seen;
            }

            _tips[finger] = Find($"Bone_{side}.{FirstFingerBone[finger] + 2:000}_end").Own.Translation;
            chains[finger, HandShape.JointsPerFinger] = new BoneTransform(seen.Apply(_tips[finger]), Quaternion.Identity, 1f);
        }

        _shape = new HandShape(chains, [.. _roots.Select(root => root.Rotation)], isLeft, isLeft ? 0.0635f : 0.0493f);

        Vector3 shoulder = _upper.At.Translation;
        Vector3 elbow = _fore.At.Translation;
        Vector3 end = hand.At.Translation;
        Vector3 along = Vector3.Normalize(end - elbow);
        (Bone, Vector3, float) Twisting(int number, float share)
        {
            Bone bone = Find($"BoneTwist_0{number}.{side}");
            return (bone, Vector3.Transform(along, Quaternion.Inverse(bone.At.Rotation)), share);
        }

        _sleeve = [Twisting(3, 0.25f), Twisting(2, 0.35f), Twisting(1, 0.3f)];
        _upperLength = Vector3.Distance(shoulder, elbow);
        _foreLength = Vector3.Distance(elbow, end);

        // The way from the wrist to the elbow, and on to the shoulder, which stays below and behind the picture.
        (Vector3 Home, Vector3 Pole) Shoulder(Vector3 toElbow, Vector3 toShoulder)
        {
            Vector3 point = end + (Vector3.Normalize(toElbow) * _foreLength);
            Vector3 home = point + (Vector3.Normalize(toShoulder) * _upperLength);
            return (home, Vector3.Normalize(LimbSolver.Reject(point - home, Vector3.Normalize(end - home))));
        }

        (_home, _pole) = (isLeft, isPistol) switch
        {
            (true, false) => Shoulder(elbow - end, new Vector3(-0.35f, -0.85f, 0.35f)),
            (true, true) => Shoulder(new Vector3(-0.38f, 0.05f, 0.92f), new Vector3(-0.25f, -0.75f, 0.6f)),
            (false, false) => Shoulder(new Vector3(0.38f, -0.42f, 0.82f), new Vector3(0f, -0.5f, 0.85f)),
            (false, true) => Shoulder(new Vector3(0.42f, -0.15f, 0.9f), new Vector3(0.25f, -0.75f, 0.6f))
        };
        _raised = !isPistol ? null
            : isLeft ? Shoulder(new Vector3(-0.26f, -0.74f, 0.56f), new Vector3(-0.2f, -0.8f, 0.5f))
            : Shoulder(new Vector3(0.25f, -0.6f, 0.8f), new Vector3(0.35f, -0.8f, 0.5f));
        _modelledPole = Vector3.Normalize(LimbSolver.Reject(elbow - shoulder, Vector3.Normalize(end - shoulder)));
    }

    /// <summary>The palm as it lay in the last <see cref="Solve"/>, in the gun's own space.</summary>
    public BoneTransform Palm { get; private set; }

    /// <summary>
    /// The hold that brings a small handle into the crook of the first two fingers.
    /// </summary>
    public HandHold Hook(Vector3 handle, Vector3 along, Vector3 outward, in FingerAngles fingers)
    {
        along = Vector3.Normalize(along);
        outward = Vector3.Normalize(LimbSolver.Reject(outward, along));
        Quaternion turn = LimbSolver.FromAxes(along, outward, Vector3.Cross(along, outward));
        Span<Quaternion> turns = stackalloc Quaternion[_fingers.Length];
        _shape.Bend(fingers, turns);
        Vector3 crook = Vector3.Zero;
        for (int finger = 1; finger <= 2; finger++)
        {
            BoneTransform last = _roots[finger];
            for (int joint = 0; joint < HandShape.JointsPerFinger; joint++)
            {
                int bone = (finger * HandShape.JointsPerFinger) + joint;
                last *= _fingers[bone].Own with { Rotation = turns[bone] };
            }

            crook += (last.Translation + last.Apply(_tips[finger])) / 4f;
        }

        return new HandHold(handle - Vector3.Transform(_shape.Palm.Inverse().Apply(crook), turn), turn, fingers);
    }

    /// <summary>Bends the arm so that the palm lies at <paramref name="goal"/>, and closes the fingers.</summary>
    /// <param name="goal">Where the palm should be, in the gun's own space.</param>
    /// <param name="wide">Keeps the elbow low while the gun is rolled over or the hand is away from it, from 0 to 1.</param>
    /// <param name="local">Receives the bones, each seen from its parent.</param>
    public void Solve(in HandHold goal, float wide, Span<BoneTransform> local)
    {
        BoneTransform rest = _wrist.At * _held;
        BoneTransform wrist = _shape.WristFor(goal.Palm);

        Vector3 home;
        Vector3 outward;
        if (_raised is (Vector3 raisedHome, Vector3 raisedPole))
        {
            // The shoulder goes along, so that the wrist bends no more down at the belt than up at the gun.
            home = Vector3.Lerp(_home, raisedHome + wrist.Translation - rest.Translation, wide);
            outward = Vector3.Lerp(_pole, raisedPole, wide);
        }
        else
        {
            // The shoulder drops as well, or the sleeve's open end would point at the eye. The left one follows the hand
            // when it leaves the handguard for the magazine or the pouch.
            Quaternion level = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, _roll * wide);
            Vector3 follow = _isLeft ? (wrist.Translation - rest.Translation) * new Vector3(0.4f, 0.7f, 1f) * wide : Vector3.Zero;
            home = Vector3.Transform(_home, level)
                + (new Vector3(0f, -0.75f, _isLeft ? 0.45f : -0.35f) * (_roll * wide)) + follow;
            outward = Vector3.Transform(Vector3.Lerp(_pole, new Vector3(-0.15f, -0.95f, 0.35f), wide), level);
        }

        (Vector3 shoulder, Vector3 elbow, Vector3 pole) = Reach(home, wrist.Translation, outward, Vector3.Transform(Vector3.UnitX, goal.Turn));

        // The same bend as in the model, turned to where the arm lies now.
        Vector3 was = Vector3.Normalize(Vector3.Cross(rest.Translation - _upper.At.Translation, _modelledPole));
        Vector3 now = Vector3.Normalize(Vector3.Cross(wrist.Translation - shoulder, pole));
        Quaternion Turned(in Bone bone, Vector3 from, Vector3 to) =>
            Basis(to, now) * Quaternion.Inverse(Basis(from, was)) * bone.At.Rotation;
        Quaternion upper = Turned(_upper, _fore.At.Translation - _upper.At.Translation, elbow - shoulder);
        Quaternion fore = Turned(_fore, rest.Translation - _fore.At.Translation, wrist.Translation - elbow);
        Quaternion toUpper = Quaternion.Inverse(_aboveUpper.Rotation);
        local[_upper.Index] = new BoneTransform(Vector3.Transform(shoulder - _aboveUpper.Translation, toUpper),
            Quaternion.Normalize(toUpper * upper), _upper.Own.Scale);
        local[_fore.Index] = _fore.Own with { Rotation = Quaternion.Normalize(Quaternion.Inverse(upper) * fore) };

        // The sleeve takes the hand's twist bit by bit.
        Quaternion straight = fore * Quaternion.Inverse(_fore.At.Rotation) * rest.Rotation;
        float twist = LimbSolver.Twist(wrist.Rotation * Quaternion.Inverse(straight), Vector3.Normalize(wrist.Translation - elbow));
        float near = twist + (MathF.Tau * MathF.Round((_twist - twist) / MathF.Tau));
        _twist = MathF.Abs(near) < 1.2f * MathF.PI ? near : twist;
        foreach (var (bone, axis, share) in _sleeve)
        {
            local[bone.Index] = bone.Own with { Rotation = bone.Own.Rotation * Quaternion.CreateFromAxisAngle(axis, _twist * share) };
        }

        local[_wrist.Index] = (_aboveWrist.Inverse() * (wrist * _held.Inverse())) with { Scale = _wrist.Own.Scale };
        foreach (var (bone, turn) in _palms)
        {
            local[bone.Index] = bone.Own with { Rotation = turn };
        }

        Span<Quaternion> turns = stackalloc Quaternion[_fingers.Length];
        _shape.Bend(goal.Fingers, turns);
        for (int i = 0; i < _fingers.Length; i++)
        {
            local[_fingers[i].Index] = _fingers[i].Own with { Rotation = turns[i] };
        }

        Palm = wrist * _shape.Palm;
    }

    /// <summary>
    /// Shoulder, elbow and the way the elbow sticks out for a wrist at <paramref name="goal"/>. The shoulder, which nobody
    /// sees, glides when the arm is too short; nothing stretches.
    /// </summary>
    private (Vector3 Shoulder, Vector3 Elbow, Vector3 Pole) Reach(Vector3 home, Vector3 goal, Vector3 rest, Vector3 fingers)
    {
        Vector3 to = goal - home;
        float far = MathF.Max(to.Length(), 1e-5f);
        Vector3 shoulder = goal - (to / far * Math.Clamp(far, 0.24f, (_upperLength + _foreLength) * 0.97f));
        Vector3 axis = Vector3.Normalize(goal - shoulder);
        // The elbow keeps its habit, but gives way so that the wrist stays as straight as it can.
        Vector3 pole = LimbSolver.Reject(rest - (fingers * 0.6f), axis);
        pole = pole.LengthSquared() > 1e-8f ? Vector3.Normalize(pole) : rest;
        return (shoulder, LimbSolver.Bend(shoulder, goal, _upperLength, _foreLength, pole).Middle, pole);
    }

    /// <summary>The turn whose X axis lies along <paramref name="x"/> and whose Z axis is <paramref name="z"/>, at right angles to it.</summary>
    private static Quaternion Basis(Vector3 x, Vector3 z)
    {
        x = Vector3.Normalize(x);
        return LimbSolver.FromAxes(x, Vector3.Cross(z, x), z);
    }
}
