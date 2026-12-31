using System.Numerics;
using System.Runtime.InteropServices;
using Dustline.Engine.Resources.Materials;

namespace Dustline.Engine.Graphics.DirectX12.Materials;

/// <summary>
/// 256-byte-aligned GPU constant buffer matching <c>cbuffer GpuMaterialConstants : register(b1)</c>
/// in <c>Shaders/Materials/TexturedEnvironment.hlsl</c>.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct GpuMaterialConstants(
    Vector4 BaseColorFactor,
    Vector4 MetallicRoughnessAoNormalScale,
    Vector4 EmissiveAndAlphaCutoff,
    uint MaterialFlagsX,
    uint MaterialFlagsY,
    uint MaterialFlagsZ,
    uint MaterialFlagsW,
    Vector4 SurfaceEffects,
    Vector4 Padding1,
    Vector4 Padding2,
    Vector4 Padding3,
    Vector4 Padding4,
    Vector4 Padding5,
    Vector4 Padding6,
    Vector4 Padding7,
    Vector4 Padding8,
    Vector4 Padding9,
    Vector4 Padding10,
    Vector4 Padding11)
{
    /// <summary>Exact 256-byte D3D12 CBV placement size.</summary>
    public const int SizeInBytes = 256;

    /// <summary>Converts a portable <see cref="SurfaceMaterialDefinition"/> into GPU constant-buffer data.</summary>
    public static GpuMaterialConstants FromDefinition(SurfaceMaterialDefinition definition)
    {
        uint flags = 0u;
        if (definition.AlphaMode == AlphaRenderMode.Mask)
        {
            flags |= 1u;
        }

        if (definition.DoubleSided)
        {
            flags |= 2u;
        }

        if (definition.HasOcclusionInOrm)
        {
            flags |= 4u;
        }

        if (definition.OverlayTextureKey is not null)
        {
            flags |= 8u;
        }

        if (definition.MayShowSkin)
        {
            flags |= 16u;
        }

        return new GpuMaterialConstants(
            BaseColorFactor: definition.BaseColorFactor,
            MetallicRoughnessAoNormalScale: new Vector4(
                definition.MetallicFactor,
                definition.RoughnessFactor,
                definition.OcclusionStrength,
                definition.NormalScale),
            EmissiveAndAlphaCutoff: new Vector4(definition.EmissiveFactor, definition.AlphaCutoff),
            MaterialFlagsX: flags,
            MaterialFlagsY: 0u,
            MaterialFlagsZ: 0u,
            MaterialFlagsW: 0u,
            SurfaceEffects: new Vector4(definition.Weathering, definition.WindSwayMeters, 0f, 0f),
            Padding1: Vector4.Zero,
            Padding2: Vector4.Zero,
            Padding3: Vector4.Zero,
            Padding4: Vector4.Zero,
            Padding5: Vector4.Zero,
            Padding6: Vector4.Zero,
            Padding7: Vector4.Zero,
            Padding8: Vector4.Zero,
            Padding9: Vector4.Zero,
            Padding10: Vector4.Zero,
            Padding11: Vector4.Zero);
    }
}
