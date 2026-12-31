using System.Numerics;
using System.Runtime.InteropServices;

namespace Dustline.Engine.Graphics.Resources;

/// <summary>
/// GPU-ready 64-byte interleaved vertex layout for textured, normal-mapped 3D models
/// matching <c>Shaders/Materials/TexturedEnvironment.hlsl</c>.
/// </summary>
/// <remarks>
/// Layout (64 bytes = 1 CPU cache line, 16-byte aligned):
/// <list type="bullet">
///   <item><description><see cref="Position"/>: offset 0, 12 bytes (<c>POSITION</c>, world/local meters)</description></item>
///   <item><description><see cref="Normal"/>: offset 12, 12 bytes (<c>NORMAL</c>, unit surface normal)</description></item>
///   <item><description><see cref="Tangent"/>: offset 24, 16 bytes (<c>TANGENT</c>, XYZ unit tangent + W handedness ±1)</description></item>
///   <item><description><see cref="TexCoord"/>: offset 40, 8 bytes (<c>TEXCOORD0</c>, glTF UV0)</description></item>
///   <item><description><see cref="Color"/>: offset 48, 16 bytes (<c>COLOR0</c>, linear RGBA vertex tint / baked AO)</description></item>
/// </list>
/// Future skeletal skinning (Phase 6) appends a secondary stream (<c>JOINTS_0</c> + <c>WEIGHTS_0</c>)
/// without changing static environment vertex stride.
/// </remarks>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct TexturedVertex(
    Vector3 Position,
    Vector3 Normal,
    Vector4 Tangent,
    Vector2 TexCoord,
    Vector4 Color)
{
    /// <summary>Exact byte stride of one <see cref="TexturedVertex"/>.</summary>
    public const int SizeInBytes = 64;
}
