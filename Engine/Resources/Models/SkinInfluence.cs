using System.Numerics;
using System.Runtime.InteropServices;

namespace Dustline.Engine.Resources.Models;

/// <summary>
/// The four joints that move a vertex and their weights, which add up to one. 24 bytes, uploaded as the second
/// vertex stream of skinned meshes (<c>BLENDINDICES</c>, <c>BLENDWEIGHT</c>).
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct SkinInfluence(ushort Joint0, ushort Joint1, ushort Joint2, ushort Joint3, Vector4 Weights)
{
    /// <summary>Exact byte stride.</summary>
    public const int SizeInBytes = 24;
}
