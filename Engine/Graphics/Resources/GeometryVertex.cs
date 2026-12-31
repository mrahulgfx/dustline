using System.Numerics;
using System.Runtime.InteropServices;

namespace Dustline.Engine.Graphics.Resources;

/// <summary>
/// GPU-ready interleaved vertex layout matching <c>Shaders/Geometry/SolidGeometry.hlsl</c>.
/// </summary>
/// <remarks>
/// Layout (48 bytes total, tightly packed):
/// <list type="bullet">
///   <item><description><see cref="Position"/>: offset 0, 12 bytes (<c>POSITION</c>, <c>R32G32B32_FLOAT</c>, world meters)</description></item>
///   <item><description><see cref="Normal"/>: offset 12, 12 bytes (<c>NORMAL</c>, <c>R32G32B32_FLOAT</c>, unit outward normal)</description></item>
///   <item><description><see cref="TexCoord"/>: offset 24, 8 bytes (<c>TEXCOORD0</c>, <c>R32G32_FLOAT</c>)</description></item>
///   <item><description><see cref="Color"/>: offset 32, 16 bytes (<c>COLOR0</c>, <c>R32G32B32A32_FLOAT</c>, RGBA [0, 1])</description></item>
/// </list>
/// </remarks>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct GeometryVertex(
    Vector3 Position,
    Vector3 Normal,
    Vector2 TexCoord,
    Vector4 Color)
{
    /// <summary>Exact stride of one vertex in bytes.</summary>
    public const int SizeInBytes = 48;
}
