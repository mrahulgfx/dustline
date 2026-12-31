using System.Numerics;
using System.Runtime.InteropServices;

namespace Dustline.Engine.Rendering;

/// <summary>What an <see cref="EffectSprite"/> looks like. The numbers match <c>Shaders/Effects/Sprites.hlsli</c>.</summary>
public enum EffectKind : uint
{
    /// <summary>A soft, ragged cloud.</summary>
    Smoke = 0,

    /// <summary>A round light that adds to what is behind it.</summary>
    Glow = 1,

    /// <summary>The pointed flame at a muzzle.</summary>
    Flash = 2,

    /// <summary>A bright line along the sprite's up axis, for tracers and sparks.</summary>
    Streak = 3,

    /// <summary>A dark hole with a pale rim, lying on a surface.</summary>
    BulletHole = 4,

    /// <summary>A bar of the crosshair, always on top.</summary>
    Crosshair = 5,

    /// <summary>Covers the whole picture: only the edges with a seed of 0, everything evenly with 1.</summary>
    Veil = 6
}

/// <summary>
/// A flat picture in the world, drawn by a procedural shader. 64 bytes, the same as one matrix, so it travels in the
/// same per-frame buffers.
/// </summary>
/// <param name="Position">Middle in world meters.</param>
/// <param name="Seed">Any number that makes this one look different from the next.</param>
/// <param name="Right">From the middle to the right edge.</param>
/// <param name="Kind">What it looks like.</param>
/// <param name="Up">From the middle to the top edge.</param>
/// <param name="Padding">Unused.</param>
/// <param name="Color">Linear colour and opacity.</param>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct EffectSprite(
    Vector3 Position,
    float Seed,
    Vector3 Right,
    EffectKind Kind,
    Vector3 Up,
    float Padding,
    Vector4 Color);
