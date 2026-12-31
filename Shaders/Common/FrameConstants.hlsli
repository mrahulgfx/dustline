// Shared frame constant buffer and lighting/fog helpers for Dustline DirectX 12 shaders.
//
// Coordinate convention:
//   Right-handed Y-up world space in meters (+X right, +Y up, -Z forward at yaw = 0).
//   Front faces use counter-clockwise winding (FrontCounterClockwise = TRUE).
//   Clip-space depth is DirectX [0, 1] (0 at near plane, 1 at far plane).
//
// Matrix convention:
//   Explicit row_major matrices match System.Numerics.Matrix4x4 memory layout with zero CPU
//   transposition. Transform row vectors with mul(float4(position, 1.0), Matrix).
//
// Constant buffer alignment:
//   Total struct size is 256 bytes (D3D12_CONSTANT_BUFFER_DATA_PLACEMENT_ALIGNMENT) matching
//   Dustline.Engine.Graphics.Resources.SceneFrameConstants.

#ifndef DUSTLINE_FRAME_CONSTANTS_HLSLI
#define DUSTLINE_FRAME_CONSTANTS_HLSLI

cbuffer FrameConstants : register(b0)
{
    row_major float4x4 World;
    row_major float4x4 ViewProjection;
    float4 SunDirectionAndAmbient;        // xyz = normalized direction toward sun, w = ambient factor
    float4 SunColor;                      // rgb = directional light color, w = wind time in seconds
    float4 FogColorAndDistance;           // rgb = horizon fog color, w = fog distance in meters
    float4 CameraWorldPositionAndMaxFog;  // xyz = eye position in meters, w = max fog blend [0, 1]
    row_major float4x4 SunViewProjection;
};

float3 ApplyDirectionalLightingAndFog(float3 baseColor, float3 worldNormal, float3 worldPosition)
{
    float3 normal = normalize(worldNormal);
    float3 sunDir = normalize(SunDirectionAndAmbient.xyz);
    float ambient = SunDirectionAndAmbient.w;

    // Half-Lambert wrap softens shadowed faces slightly while preserving directional contrast.
    float ndotl = saturate(dot(normal, sunDir));
    float3 directLight = SunColor.rgb * ndotl;
    float3 litColor = baseColor * (ambient + (1.0f - ambient) * directLight);

    float viewDistance = distance(worldPosition, CameraWorldPositionAndMaxFog.xyz);
    float fogFactor = saturate(viewDistance / max(FogColorAndDistance.w, 1.0f));
    fogFactor = min(fogFactor, CameraWorldPositionAndMaxFog.w);

    return lerp(litColor, FogColorAndDistance.rgb, fogFactor);
}

#endif
