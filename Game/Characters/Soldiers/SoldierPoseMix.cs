using System.Numerics;

namespace Dustline.Game.Characters.Soldiers;

/// <summary>Adds up poses by weight. Reused every step, so mixing allocates nothing.</summary>
internal sealed class SoldierPoseMix
{
    private const float SmallestWeight = 0.001f;
    private readonly Vector4[] _turns = new Vector4[SoldierPose.Bones.Length];
    private Vector3 _hips;
    private float _weight;

    public void Clear()
    {
        Array.Clear(_turns);
        _hips = Vector3.Zero;
        _weight = 0f;
    }

    /// <summary>Adds the pose at <paramref name="part"/> of a clip's round, from 0 to 1.</summary>
    public void Add(MovementClips.Clip clip, float part, float weight)
    {
        (SoldierPose from, SoldierPose to, float amount) = clip.Around(part);
        Add(from, weight * (1f - amount));
        Add(to, weight * amount);
    }

    public void Add(SoldierPose pose, float weight)
    {
        if (weight < SmallestWeight)
        {
            return;
        }

        _weight += weight;
        _hips += pose.Hips * weight;
        for (int i = 0; i < _turns.Length; i++)
        {
            Quaternion turn = pose.Turns[i];
            var value = new Vector4(turn.X, turn.Y, turn.Z, turn.W);
            // A quaternion and its negative are the same turn; summing opposite ones would cancel out.
            _turns[i] += value * (Vector4.Dot(_turns[i], value) < 0f ? -weight : weight);
        }
    }

    public void WriteTo(SoldierPose pose)
    {
        pose.Hips = _hips / _weight;
        for (int i = 0; i < _turns.Length; i++)
        {
            Vector4 turn = Vector4.Normalize(_turns[i]);
            pose.Turns[i] = new Quaternion(turn.X, turn.Y, turn.Z, turn.W);
        }
    }
}
