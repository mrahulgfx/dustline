// Solid 3D geometry vertex and pixel shaders for Dustline Phase 2 DirectX 12 foundation.
// Shader Model: vs_5_0 / ps_5_0 (compatible with both Windows d3dcompiler_47.dll and DXC).
// Input layout matches Dustline.Engine.Graphics.Resources.GeometryVertex (48 bytes/vertex).

#include "../Common/FrameConstants.hlsli"

struct VSInput
{
    float3 Position : POSITION;
    float3 Normal   : NORMAL;
    float2 TexCoord : TEXCOORD0;
    float4 Color    : COLOR0;
};

struct PSInput
{
    float4 ClipPosition  : SV_POSITION;
    float3 WorldPosition : TEXCOORD0;
    float3 WorldNormal   : TEXCOORD1;
    float2 TexCoord      : TEXCOORD2;
    float4 Color         : COLOR0;
};

PSInput VSMain(VSInput input)
{
    PSInput output;

    float4 worldPosition = mul(float4(input.Position, 1.0f), World);
    output.ClipPosition = mul(worldPosition, ViewProjection);
    output.WorldPosition = worldPosition.xyz;
    // Uniform-scale rigid transforms allow rotating normals with the upper 3x3 of World.
    output.WorldNormal = normalize(mul(input.Normal, (float3x3)World));
    output.TexCoord = input.TexCoord;
    output.Color = input.Color;

    return output;
}

float4 PSMain(PSInput input) : SV_TARGET
{
    float3 shaded = ApplyDirectionalLightingAndFog(
        input.Color.rgb,
        input.WorldNormal,
        input.WorldPosition);

    return float4(shaded, input.Color.a);
}
