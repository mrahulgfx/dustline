using System.Numerics;

namespace Dustline.Engine.Animation;

/// <summary>Immutable node tree of a model in its rest pose. Every node comes after its parent.</summary>
/// <param name="Names">Node names.</param>
/// <param name="Parents">Index of each node's parent, or -1.</param>
/// <param name="Rest">Each node seen from its parent as the model was made.</param>
/// <param name="Joints">Node behind each joint number used by <c>SkinInfluence</c>. Empty without a skin.</param>
/// <param name="InverseBinds">Takes a vertex from model space to its joint's space.</param>
public sealed record Skeleton(
    string[] Names,
    int[] Parents,
    BoneTransform[] Rest,
    int[] Joints,
    Matrix4x4[] InverseBinds)
{
    /// <summary>Index of the node called <paramref name="name"/>.</summary>
    /// <exception cref="KeyNotFoundException">Thrown when the model has no such node.</exception>
    public int Find(string name)
    {
        int index = Array.IndexOf(Names, name);
        return index >= 0 ? index : throw new KeyNotFoundException($"The model has no node called '{name}'.");
    }

    /// <summary>Places every node in model space from its own transform and its parent's.</summary>
    /// <param name="local">Each node seen from its parent.</param>
    /// <param name="global">Receives each node in model space.</param>
    public void Spread(ReadOnlySpan<BoneTransform> local, Span<BoneTransform> global)
    {
        for (int i = 0; i < local.Length; i++)
        {
            global[i] = Parents[i] < 0 ? local[i] : global[Parents[i]] * local[i];
        }
    }

    /// <summary>Writes the matrix of every joint that takes a vertex from the bind pose to the world.</summary>
    public void WritePalette(ReadOnlySpan<BoneTransform> global, in Matrix4x4 world, Span<Matrix4x4> palette)
    {
        for (int i = 0; i < Joints.Length; i++)
        {
            palette[i] = InverseBinds[i] * global[Joints[i]].ToMatrix() * world;
        }
    }
}
