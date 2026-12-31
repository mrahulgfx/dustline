using System.Numerics;
using Dustline.Engine.Animation;

namespace Dustline.Game.Characters.Hands;

/// <summary>
/// How one hand of a skeleton was made: where its palm lies seen from the wrist, and which way each finger bone
/// points. The same angles give the same hand on every skeleton.
/// </summary>
/// <remarks>Ported from <c>GameInRust/native/src/grip.rs</c>.</remarks>
public sealed class HandShape
{
    public const int JointsPerFinger = 3;

    private readonly bool _isLeft;
    private readonly Quaternion[] _bases;
    private readonly Quaternion[,] _rests = new Quaternion[FingerAngles.FingerCount, JointsPerFinger];
    private readonly Vector3[,] _steps = new Vector3[FingerAngles.FingerCount, JointsPerFinger];

    /// <param name="chains">Three bones and the end of each finger, thumb first, seen from the wrist.</param>
    /// <param name="bases">The turn of what each finger's first bone hangs from, seen from the wrist.</param>
    /// <param name="isLeft">Which hand.</param>
    /// <param name="skinThickness">How far the palm's skin lies in front of its bones, in the skeleton's measure.</param>
    /// <param name="scale">Scale of the hand in the space the palm is used in.</param>
    public HandShape(BoneTransform[,] chains, Quaternion[] bases, bool isLeft, float skinThickness, float scale = 1f)
    {
        _isLeft = isLeft;
        _bases = bases;
        Vector3 Root(int finger) => chains[finger, 0].Translation;
        Vector3 curl = Vector3.Zero;
        for (int finger = 0; finger < FingerAngles.FingerCount; finger++)
        {
            for (int joint = 0; joint < JointsPerFinger; joint++)
            {
                _rests[finger, joint] = chains[finger, joint].Rotation;
                _steps[finger, joint] = Vector3.Normalize(chains[finger, joint + 1].Translation - chains[finger, joint].Translation);
            }

            if (finger > 0)
            {
                curl += chains[finger, JointsPerFinger].Translation - Root(finger);
            }
        }

        Quaternion axes = LimbSolver.Frame(Root(2), Root(1) - Root(4));
        Vector3 along = Vector3.Transform(Vector3.UnitX, axes);
        Vector3 outward = Vector3.Transform(Vector3.UnitZ, axes) * (isLeft ? 1f : -1f);
        // Fingers always curl towards the palm.
        if (Vector3.Dot(curl, outward) < 0f)
        {
            outward = -outward;
        }

        Vector3 middle = ((Root(1) + Root(2) + Root(3) + Root(4)) / 4f * 0.62f) + (outward * skinThickness);
        Palm = new BoneTransform(middle * scale, LimbSolver.FromAxes(along, outward, Vector3.Cross(along, outward)), 1f);
    }

    /// <summary>The palm seen from the wrist.</summary>
    public BoneTransform Palm { get; }

    /// <summary>Where the wrist has to be for the palm to lie at <paramref name="palm"/>.</summary>
    public BoneTransform WristFor(in BoneTransform palm)
    {
        Quaternion rotation = Quaternion.Normalize(palm.Rotation * Quaternion.Inverse(Palm.Rotation));
        return new BoneTransform(palm.Translation - Vector3.Transform(Palm.Translation, rotation), rotation, 1f);
    }

    /// <summary>Writes the turn of every finger bone seen from its parent: three for the thumb, then for each finger.</summary>
    public void Bend(in FingerAngles angles, Span<Quaternion> turns)
    {
        Vector3 along = Vector3.Transform(Vector3.UnitX, Palm.Rotation);
        Vector3 outward = Vector3.Transform(Vector3.UnitY, Palm.Rotation);
        // Towards the forefinger's side.
        Vector3 across = Vector3.Cross(along, outward) * (_isLeft ? -1f : 1f);
        for (int finger = 0; finger < FingerAngles.FingerCount; finger++)
        {
            ReadOnlySpan<float> own = ((ReadOnlySpan<float>)angles).Slice(finger * FingerAngles.AnglesPerFinger, FingerAngles.AnglesPerFinger);
            float side = float.DegreesToRadians(own[0]);
            float roll = float.DegreesToRadians(own[4]);
            Vector3 ahead = along;
            Vector3 inward = outward;
            if (finger == 0)
            {
                // The thumb starts out beside the hand; its spread brings it round in front of the palm.
                ahead = Vector3.Normalize((along * 0.62f) + (across * 0.78f));
                inward = Vector3.Normalize((outward * 0.8f) - (across * 0.6f) + (along * 0.1f));
                float towards = Vector3.Dot(Vector3.Cross(along, across), outward) > 0f ? side : -side;
                ahead = Vector3.Transform(ahead, Quaternion.CreateFromAxisAngle(along, towards));
                inward = Vector3.Normalize(LimbSolver.Reject(inward, ahead));
            }

            Vector3 axis = Vector3.Cross(ahead, inward);
            if (finger > 0)
            {
                Quaternion spread = Quaternion.CreateFromAxisAngle(outward, side);
                ahead = Vector3.Transform(ahead, spread);
                axis = Vector3.Transform(axis, spread);
            }

            axis = Vector3.Transform(axis, Quaternion.CreateFromAxisAngle(ahead, roll));
            float bend = 0f;
            Quaternion above = _bases[finger];
            for (int joint = 0; joint < JointsPerFinger; joint++)
            {
                bend += float.DegreesToRadians(own[joint + 1]);
                Quaternion now = Quaternion.CreateFromAxisAngle(axis, bend)
                    * LimbSolver.RotationBetween(_steps[finger, joint], ahead) * _rests[finger, joint];
                turns[(finger * JointsPerFinger) + joint] = Quaternion.Normalize(Quaternion.Inverse(above) * now);
                above = now;
            }
        }
    }
}
