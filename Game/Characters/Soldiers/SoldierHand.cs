using System.Numerics;
using Dustline.Engine.Animation;
using Dustline.Game.Characters.Hands;

namespace Dustline.Game.Characters.Soldiers;

/// <summary>One hand of the soldiers' skeleton and the bones its fingers hang on.</summary>
internal sealed class SoldierHand
{
    private const int FingerBones = FingerAngles.FingerCount * HandShape.JointsPerFinger;
    private static readonly string[] FingerNames = ["Thumb", "Index", "Middle", "Ring", "Pinky"];

    private readonly int[] _bones = new int[FingerBones];
    private readonly HandShape _shape;

    /// <param name="skeleton">The soldiers' skeleton.</param>
    /// <param name="find">Finds a bone by its plain name.</param>
    /// <param name="isLeft">Which hand.</param>
    /// <param name="skinThickness">How far the palm's skin lies in front of its bones, in meters.</param>
    /// <param name="handScale">Scale of the hand bone in model space.</param>
    public SoldierHand(Skeleton skeleton, Func<string, int> find, bool isLeft, float skinThickness, float handScale)
    {
        var chains = new BoneTransform[FingerAngles.FingerCount, HandShape.JointsPerFinger + 1];
        for (int finger = 0; finger < FingerAngles.FingerCount; finger++)
        {
            BoneTransform seen = BoneTransform.Identity;
            for (int joint = 0; joint <= HandShape.JointsPerFinger; joint++)
            {
                int bone = find($"{(isLeft ? "Left" : "Right")}Hand{FingerNames[finger]}{joint + 1}");
                seen *= skeleton.Rest[bone];
                chains[finger, joint] = seen;
                if (joint < HandShape.JointsPerFinger)
                {
                    _bones[(finger * HandShape.JointsPerFinger) + joint] = bone;
                }
            }
        }

        Quaternion[] bases = [.. Enumerable.Repeat(Quaternion.Identity, FingerAngles.FingerCount)];
        _shape = new HandShape(chains, bases, isLeft, skinThickness, handScale);
    }

    /// <summary>The way from the wrist to the fingers for a wrist turned like this.</summary>
    public Vector3 Pointing(Quaternion wrist) => Vector3.Transform(Vector3.UnitX, wrist * _shape.Palm.Rotation);

    /// <summary>Where the wrist has to be for the palm to lie at <paramref name="palm"/>.</summary>
    public BoneTransform WristFor(BoneTransform palm) => _shape.WristFor(palm);

    /// <summary>Bends the fingers towards these angles: not at all at 0, all the way at 1.</summary>
    public void Close(in FingerAngles angles, Span<BoneTransform> local, float amount = 1f)
    {
        Span<Quaternion> turns = stackalloc Quaternion[FingerBones];
        _shape.Bend(angles, turns);
        for (int i = 0; i < FingerBones; i++)
        {
            ref BoneTransform bone = ref local[_bones[i]];
            bone = bone with { Rotation = Quaternion.Slerp(bone.Rotation, turns[i], amount) };
        }
    }
}
