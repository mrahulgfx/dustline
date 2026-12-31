using System.Numerics;

namespace Dustline.Engine.Animation;

/// <summary>Place, turn and uniform scale of a bone. <c>parent * child</c> gives the child in the parent's space.</summary>
public readonly record struct BoneTransform(Vector3 Translation, Quaternion Rotation, float Scale)
{
    /// <summary>No movement, no turn, unit scale.</summary>
    public static readonly BoneTransform Identity = new(Vector3.Zero, Quaternion.Identity, 1f);

    /// <summary>Applies <paramref name="child"/> first, then <paramref name="parent"/>.</summary>
    public static BoneTransform operator *(in BoneTransform parent, in BoneTransform child) => new(
        parent.Apply(child.Translation),
        Quaternion.Normalize(parent.Rotation * child.Rotation),
        parent.Scale * child.Scale);

    /// <summary>The transform that undoes this one.</summary>
    public BoneTransform Inverse()
    {
        Quaternion back = Quaternion.Inverse(Rotation);
        return new BoneTransform(Vector3.Transform(-Translation, back) / Scale, back, 1f / Scale);
    }

    /// <summary>Takes a point from this bone's space to its parent's.</summary>
    public Vector3 Apply(Vector3 point) => Translation + Vector3.Transform(point * Scale, Rotation);

    /// <summary>The same transform as a row-vector matrix.</summary>
    public Matrix4x4 ToMatrix() =>
        Matrix4x4.CreateScale(Scale) * Matrix4x4.CreateFromQuaternion(Rotation) * Matrix4x4.CreateTranslation(Translation);
}
