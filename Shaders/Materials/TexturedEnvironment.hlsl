// Textured, normal-mapped, ORM-aware, hardware-instanced HLSL shader for Dustline.
// Shader Model: vs_5_0 / ps_5_0 (compatible with d3dcompiler_47.dll and DXC).
//
// Bindings:
//   b0 : FrameConstants (ViewProjection, SunDirectionAndAmbient, SunColor, FogColorAndDistance, CameraWorldPositionAndMaxFog)
//   b1 : GpuMaterialConstants (BaseColorFactor, MetallicRoughnessAoNormalScale, EmissiveAndAlphaCutoff, MaterialFlags)
//   b2 : DrawBatchConstants (FirstInstanceIndex)
//   b3 : IndoorLamps (ceiling lamps and the room each one lights)
//   t0 : BaseColorTexture (sRGB)
//   t1 : NormalTexture (Linear tangent-space XY(Z))
//   t2 : OrmTexture (Linear glTF ORM: R = AO, G = Roughness, B = Metallic)
//   t3 : EmissiveTexture (sRGB)
//   t4 : OverlayTexture (sRGB paving), t7 : OverlayNormalTexture
//   b4 : MovingSun (sun projection around the eye), t8 : MovingSunDepth (its shadow map of moving models)
//   t5 : SunDepth (static sun shadow map)
//   t6 : InstanceWorlds (StructuredBuffer<row_major float4x4> world matrices, or joints of skinned models)
//   s0 : Anisotropic Wrap Sampler (8x anisotropy)

#include "../Common/FrameConstants.hlsli"
#include "../Common/Atmosphere.hlsli"
#include "../Common/Noise.hlsli"
#include "../Common/Display.hlsli"

cbuffer GpuMaterialConstants : register(b1)
{
    float4 BaseColorFactor;                 // linear RGBA multiplier
    float4 MetallicRoughnessAoNormalScale;  // x = metallic, y = roughness, z = aoStrength, w = normalScale
    float4 EmissiveAndAlphaCutoff;          // xyz = emissiveFactor, w = alphaCutoff
    uint4 MaterialFlags;                    // x: bit0 = AlphaMask, bit1 = DoubleSided, bit2 = HasOrmAo, bit3 = Paving, bit4 = MayShowSkin
    float4 SurfaceEffects;                  // x = weathering, y = wind sway in meters
};

cbuffer DrawBatchConstants : register(b2)
{
    uint FirstInstanceIndex;
    uint3 BatchPadding;
};

#define MAX_LAMPS 16
struct IndoorLamp
{
    float4 Position;
    float4 RoomMin;
    float4 RoomMax;
};
cbuffer IndoorLamps : register(b3)
{
    uint4 LampCount;                        // x = lamps in use
    IndoorLamp Lamps[MAX_LAMPS];
};

Texture2D<float4> BaseColorTexture : register(t0);
Texture2D<float4> NormalTexture    : register(t1);
Texture2D<float4> OrmTexture       : register(t2);
Texture2D<float4> EmissiveTexture  : register(t3);
struct InstanceTransform { row_major float4x4 World; };
StructuredBuffer<InstanceTransform> InstanceWorlds : register(t6);
Texture2D<float4> OverlayTexture : register(t4);
Texture2D<float4> OverlayNormalTexture : register(t7);
SamplerState AnisotropicWrapSampler : register(s0);

struct VSInput
{
    float3 Position : POSITION;
    float3 Normal   : NORMAL;
    float4 Tangent  : TANGENT;
    float2 TexCoord : TEXCOORD0;
    float4 Color    : COLOR0;
};

struct PSInput
{
    float4 ClipPosition  : SV_POSITION;
    float3 WorldPosition : TEXCOORD0;
    float3 WorldNormal   : TEXCOORD1;
    float4 WorldTangent  : TEXCOORD2;
    float2 TexCoord      : TEXCOORD3;
    float4 Color         : COLOR0;
};

PSInput Place(VSInput input, row_major float4x4 worldMatrix)
{
    PSInput output;
    float4 worldPos = mul(float4(input.Position, 1.0f), worldMatrix);
    if (SurfaceEffects.y > 0)
    {
        // Roots stay put and tips lean. Neighbours lag behind each other like a passing gust.
        float gust = sin(SunColor.w * 1.9f - worldPos.x * 0.7f - worldPos.z * 0.45f)
                   + 0.4f * sin(SunColor.w * 4.7f + worldPos.x * 2.3f);
        float height = max(0, worldPos.y - worldMatrix[3].y);
        worldPos.xz += float2(0.9f, 0.4f) * (gust * SurfaceEffects.y * height * height);
    }
    output.ClipPosition = mul(worldPos, ViewProjection);
    output.WorldPosition = worldPos.xyz;

    float3x3 normalMatrix = (float3x3)worldMatrix;
    float3 rawNormal = mul(input.Normal, normalMatrix);
    float normalLen = length(rawNormal);
    output.WorldNormal = normalLen > 1e-5f ? (rawNormal / normalLen) : float3(0.0f, 1.0f, 0.0f);

    float3 rawTangent = mul(input.Tangent.xyz, normalMatrix);
    float tangentLen = length(rawTangent);
    output.WorldTangent = float4(
        tangentLen > 1e-4f ? (rawTangent / tangentLen) : float3(1.0f, 0.0f, 0.0f),
        input.Tangent.w);

    output.TexCoord = input.TexCoord;
    output.Color = input.Color;
    return output;
}

PSInput VSMain(VSInput input, uint instanceId : SV_InstanceID)
{
    return Place(input, InstanceWorlds[FirstInstanceIndex + instanceId].World);
}

PSInput VSSkinned(VSInput input, uint4 joints : BLENDINDICES, float4 weights : BLENDWEIGHT)
{
    row_major float4x4 blended = 0;
    [unroll] for (uint i = 0; i < 4; ++i)
    {
        blended += InstanceWorlds[FirstInstanceIndex + joints[i]].World * weights[i];
    }
    return Place(input, blended);
}

Texture2D<float> SunDepth : register(t5);
Texture2D<float> MovingSunDepth : register(t8);
cbuffer MovingSun : register(b4)
{
    row_major float4x4 MovingSunUnused;
    row_major float4x4 MovingSunProjection;
};
SamplerComparisonState SunSampler : register(s1);

void PSShadow(PSInput input)
{
    if ((MaterialFlags.x & 1u) != 0u)
    {
        float alpha = BaseColorTexture.Sample(AnisotropicWrapSampler, input.TexCoord).a;
        clip(alpha * BaseColorFactor.a - EmissiveAndAlphaCutoff.w);
    }
}

// Nine filtered comparisons against one shadow map. Beyond its edge everything is lit.
float MapVisibility(Texture2D<float> map, float3 light)
{
    float2 uv = light.xy * float2(0.5f, -0.5f) + 0.5f;
    float edge = max(abs(light.x), abs(light.y));
    if (edge >= 1 || light.z <= 0 || light.z >= 1) return 1;

    uint width, height;
    map.GetDimensions(width, height);
    float visibility = 0;
    [unroll] for (int y = -1; y <= 1; ++y)
    {
        [unroll] for (int x = -1; x <= 1; ++x)
        {
            float2 offset = float2(x, y) / float2(width, height);
            visibility += map.SampleCmpLevelZero(SunSampler, uv + offset, light.z - 0.000045f);
        }
    }
    return lerp(visibility / 9, 1, smoothstep(0.88f, 1, edge));
}

float SunVisibility(float3 position, float3 normal, float3 sun)
{
    // Move the receiver along the geometric normal, never the texture's high-frequency normal.
    float incidence = saturate(dot(normal, sun));
    float3 receiver = position + normal * (0.012f + 0.095f * (1.0f - incidence));
    float visibility = MapVisibility(SunDepth, mul(float4(receiver, 1), SunViewProjection).xyz);
    return min(visibility, MapVisibility(MovingSunDepth, mul(float4(receiver, 1), MovingSunProjection).xyz));
}

// How much sunlit dust hangs between the eye and a place. Where a house throws its shadow into the air there is none, which shows
// the light as beams. Six looks at the fixed shadow map, moved by a different part of a step in every pixel, are enough for so little.
float SunlitDust(float3 position, float eyeDistance, float2 pixel)
{
    const float FAR_METERS = 42;
    float3 eye = CameraWorldPositionAndMaxFog.xyz;
    float reach = min(eyeDistance, FAR_METERS);
    float3 way = (position - eye) / max(eyeDistance, 0.01f) * reach / 6;
    float start = frac(52.9829189f * frac(dot(pixel, float2(0.06711056f, 0.00583715f))));
    float lit = 0;
    [unroll] for (int i = 0; i < 6; ++i)
    {
        float3 light = mul(float4(eye + way * (i + start), 1), SunViewProjection).xyz;
        bool isOnMap = all(abs(light.xy) < 1) && light.z > 0 && light.z < 1;
        lit += isOnMap ? SunDepth.SampleCmpLevelZero(SunSampler, light.xy * float2(0.5f, -0.5f) + 0.5f, light.z) : 1;
    }
    return lit / 6 * (1 - exp(-reach * 0.0042f)) * (1 - 0.85f * FogColorAndDistance.z) * saturate(CameraWorldPositionAndMaxFog.w * 4) * saturate(SunColor.g * 2);
}

struct Surface
{
    float3 Albedo;
    float3 Normal;
    float Roughness;
    float Metallic;
    float3 Scatter;     // how far light creeps round into the shadow side, per colour
};

// Diffuse and specular light from one direction: GGX distribution, correlated Smith visibility, Schlick Fresnel.
float3 Shade(Surface surface, float3 toEye, float3 toLight)
{
    float3 halfVector = normalize(toLight + toEye);
    float facing = dot(surface.Normal, toLight);
    float ndotl = saturate(facing);
    float ndoth = saturate(dot(surface.Normal, halfVector));
    float ndotv = saturate(dot(surface.Normal, toEye));

    const float pi = 3.14159265f;
    float alpha = max(surface.Roughness * surface.Roughness, 0.012f);
    float a2 = alpha * alpha;
    float den = ndoth * ndoth * (a2 - 1) + 1;
    float distribution = a2 / (pi * den * den);
    float lambdaV = ndotl * sqrt(ndotv * ndotv * (1 - a2) + a2);
    float lambdaL = ndotv * sqrt(ndotl * ndotl * (1 - a2) + a2);
    float smith = 0.5f / max(lambdaV + lambdaL, 0.0001f);
    float3 f0 = lerp(0.04f, surface.Albedo, surface.Metallic);
    float3 fresnel = f0 + (1 - f0) * pow(1 - saturate(dot(toEye, halfVector)), 5);
    float3 diffuse = surface.Albedo * (1 - surface.Metallic) * (1 - fresnel);
    float3 scattered = saturate((facing + surface.Scatter) / ((1 + surface.Scatter) * (1 + surface.Scatter)));
    return diffuse / pi * scattered + distribution * smith * fresnel * ndotl;
}

// How much light from all around a surface reflects: more at grazing angles, less the rougher it is.
// Karis' fit of the split-sum integral, without a lookup texture.
float3 ReflectSurroundings(float3 f0, float roughness, float ndotv)
{
    float4 r = roughness * float4(-1, -0.0275f, -0.572f, 0.022f) + float4(1, 0.0425f, 1.04f, -0.04f);
    float a = min(r.x * r.x, exp2(-9.28f * ndotv)) * r.x + r.y;
    return f0 * (r.z - 1.04f * a) + (r.w + 1.04f * a);
}

// Skin is redder than any cloth, leather or sand on a soldier. It is a little less orange in life than under the
// scanners' lamps, and red light goes further through it than green and blue.
void LightLikeSkin(inout Surface surface)
{
    float3 color = surface.Albedo;
    float skin = smoothstep(1.55f, 1.85f, color.r / max(color.g, 1e-3f)) * smoothstep(0.06f, 0.14f, color.r) * (1 - smoothstep(0.55f, 0.75f, 1 - color.b / max(color.g, 1e-3f)));
    surface.Albedo = lerp(color, dot(color, float3(0.3f, 0.59f, 0.11f)), 0.12f * skin) * (1 - 0.24f * skin);
    surface.Scatter = float3(0.30f, 0.12f, 0.06f) * skin;
    surface.Roughness = lerp(surface.Roughness, max(surface.Roughness, 0.42f), skin);
}

// Normals that differ within one pixel would sparkle: such a surface looks rougher from there.
// After Tokuyoshi and Kaplanyan, "Improved Geometric Specular Antialiasing".
float RoughnessFromAfar(float roughness, float3 normal)
{
    float3 across = ddx(normal);
    float3 down = ddy(normal);
    float spread = min(0.5f * (dot(across, across) + dot(down, down)), 0.18f);
    float alpha = roughness * roughness;
    return sqrt(sqrt(saturate(alpha * alpha + spread)));
}

// Light from the ceiling lamps of the room the point is in. Walls bound each lamp, so none leaks outside.
float3 LampLight(Surface surface, float3 position, float3 toEye, out bool indoors, out float warmth)
{
    float3 light = 0;
    indoors = false;
    warmth = 1;
    for (uint i = 0; i < LampCount.x; ++i)
    {
        if (any(position < Lamps[i].RoomMin.xyz) || any(position > Lamps[i].RoomMax.xyz)) continue;
        float3 toLamp = Lamps[i].Position.xyz - position;
        float squared = dot(toLamp, toLamp);
        if (Lamps[i].Position.w > 1.5f)
        {
            // A lamp on a mast lights a pool of the night that ends before the edge of its box.
            float window = saturate(1 - squared / 200.0f);
            light += Shade(surface, toEye, toLamp / sqrt(squared)) * (5.5f * window * window / (squared + 9.0f));
            continue;
        }

        indoors = true;
        warmth = Lamps[i].Position.w;
        light += Shade(surface, toEye, toLamp / sqrt(squared)) / (squared + 0.6f);
    }
    return light * lerp(float3(0.86f, 0.93f, 1.0f), float3(1.0f, 0.90f, 0.76f), warmth) * 12.0f;
}

// The weather of the level: x = wet, y = snow on what faces up, z = clouds, w = distance of the haze.
#define WETNESS FogColorAndDistance.x
#define SNOW FogColorAndDistance.y
#define CLOUDS FogColorAndDistance.z

// The sky with its clouds, as bright as the time of day. Clear air is what Atmosphere.hlsli works out.
float3 SkyLight(float3 direction, float3 sun)
{
    float level = SunDirectionAndAmbient.w / (0.38f * sqrt(min(1.0f, sun.y / 0.782f)));
    float3 grey = float3(0.44f, 0.49f, 0.55f) * (0.72f + 0.38f * saturate(direction.y));
    return lerp(SkyRadiance(direction, sun), grey, CLOUDS) * level;
}

float3 HazeLight(float3 viewDirection, float3 sun)
{
    float level = SunDirectionAndAmbient.w / (0.38f * sqrt(min(1.0f, sun.y / 0.782f)));
    return lerp(HazeRadiance(viewDirection, sun), float3(0.42f, 0.46f, 0.51f), CLOUDS) * level;
}

// Rain darkens what drinks it and leaves a film on what lies flat, with puddles in the hollows. Snow covers what faces up.
void Soak(inout Surface surface, float3 position, float3 normal)
{
    float flat = smoothstep(0.35f, 0.95f, normal.y);
    float puddle = smoothstep(0.55f, 0.72f, Noise(position.xz * 0.37f) * 0.7f + Noise(position.xz * 1.9f) * 0.3f) * flat;
    surface.Albedo *= 1 - WETNESS * (0.26f + 0.22f * puddle) * (1 - surface.Metallic);
    surface.Roughness = lerp(surface.Roughness, lerp(0.42f, 0.09f, puddle), WETNESS * (0.35f + 0.65f * flat));
    surface.Normal = normalize(lerp(surface.Normal, normal, WETNESS * puddle));

    float drift = Noise(position.xz * 0.6f) * 0.24f + Noise(position.xz * 3.1f + position.y) * 0.16f;
    float cover = SNOW * smoothstep(0.50f, 0.74f, normal.y - 0.2f + drift);
    // Needles show through what lies on them.
    cover *= (MaterialFlags.x & 2u) != 0u ? 0.25f + 0.65f * smoothstep(0.35f, 0.6f, Noise(position.xz * 4.3f + position.y * 2.1f)) : 1;
    float glint = Noise(position.xz * 21.0f);
    surface.Albedo = lerp(surface.Albedo, float3(0.80f, 0.84f, 0.90f) * (0.93f + 0.07f * glint), cover);
    surface.Roughness = lerp(surface.Roughness, 0.72f, cover);
    surface.Metallic *= 1 - cover;
    surface.Normal = normalize(lerp(surface.Normal, normal, cover * 0.8f));
}

// Dust, faded patches and rain streaks. Tiled wall textures repeat every few metres without them.
void Weather(inout float3 albedo, inout float roughness, float3 position, float3 normal)
{
    float2 along = float2(dot(position.xz, float2(normal.z, -normal.x)), position.y);
    float patches = Noise(position.xz * 0.31f + position.y * 0.47f);
    float streaks = Noise(along * float2(5.5f, 0.35f)) * (1 - abs(normal.y));
    albedo *= 1 + SurfaceEffects.x * (0.42f * (patches - 0.5f) - 0.30f * streaks * streaks);

    // Sand banks up against the foot of a wall and settles on what faces the sky.
    float speckle = Noise(position.xz * 3.1f + position.y * 2.3f);
    float foot = exp(-max(position.y, 0) * 2.6f) * (0.35f + 0.65f * speckle) * (1 - abs(normal.y));
    float grain = Noise(position.xz * 13.0f);
    float settled = smoothstep(0.7f, 1.0f, normal.y) * (0.08f + 0.34f * patches * (0.4f + 0.6f * grain));
    float sand = SurfaceEffects.x * saturate(foot + settled);
    albedo = lerp(albedo, float3(0.44f, 0.27f, 0.145f), sand);
    roughness = lerp(roughness, 0.95f, sand);
}

// Worn asphalt with sand drifting over it, a gravel shoulder and the ruts of passing trucks.
void PaveRoad(inout float3 albedo, inout float roughness, inout float3 normalSample, float2 texCoord, float2 ground, float encodedDistance)
{
    float outside = encodedDistance * 12.0f - 4.0f;
    float broad = Noise(ground * 0.23f);
    float medium = Noise(ground * 1.1f + 19.0f);
    float fine = Noise(ground * 4.7f);

    // Two scales of the same sand at different angles hide its six metre tile.
    float2 turned = float2(texCoord.x * 0.31f - texCoord.y * 0.19f, texCoord.x * 0.19f + texCoord.y * 0.31f);
    albedo = lerp(albedo, BaseColorTexture.Sample(AnisotropicWrapSampler, turned).rgb, 0.45f) * (0.82f + 0.34f * broad);

    float rut = exp(-pow((outside + 0.62f) / 0.24f, 2)) + exp(-pow((outside + 2.02f) / 0.24f, 2));
    rut = saturate(rut) * (0.35f + 0.65f * medium);
    float crumble = Noise(ground * 17.0f);
    float edge = outside + (broad - 0.5f) * 0.8f + (medium - 0.5f) * 0.6f + (fine - 0.5f) * 0.4f + (crumble - 0.5f) * 0.25f;
    float gravel = (1 - smoothstep(0.1f, 1.1f, edge)) * 0.45f;
    float paved = 1 - smoothstep(-0.12f, 0.02f, edge);
    // Sand lies in the hollows of the surface first, which gives the drifts a grainy rim instead of a blur.
    float sandDepth = 0.45f * broad + 0.35f * medium + 0.10f * fine + 0.10f * crumble + 0.16f * smoothstep(-1.3f, 0, edge) - 0.10f * rut;
    paved *= 1 - 0.8f * smoothstep(0.60f, 0.72f, sandDepth);
    float coverage = max(gravel * (0.45f + 0.55f * fine), paved);
    if (coverage <= 0.003f) return;

    float2 roadCoord = texCoord * 2.3f;
    float3 asphalt = OverlayTexture.Sample(AnisotropicWrapSampler, roadCoord).rgb;
    float3 asphaltNormal = OverlayNormalTexture.Sample(AnisotropicWrapSampler, roadCoord).xyz * 2 - 1;
    // Loose shoulder stone keeps the colour of the desert; the paving itself is dark and polished by tyres.
    float3 stone = asphalt * lerp(float3(0.92f, 0.76f, 0.58f), float3(0.40f, 0.385f, 0.37f) * (1 - 0.18f * rut), paved);
    albedo = lerp(albedo, stone, coverage);
    normalSample.xy = lerp(normalSample.xy, asphaltNormal.xy, coverage);
    roughness = lerp(roughness, 0.86f - 0.12f * rut, paved);
}

float4 PSMain(PSInput input, bool isFrontFace : SV_IsFrontFace) : SV_TARGET
{
    float4 texColor = BaseColorTexture.Sample(AnisotropicWrapSampler, input.TexCoord);
    bool alphaMask = (MaterialFlags.x & 1u) != 0u;
    bool doubleSided = (MaterialFlags.x & 2u) != 0u;
    bool hasOrmAo = (MaterialFlags.x & 4u) != 0u;
    bool paving = (MaterialFlags.x & 8u) != 0u;

    float effectiveAlpha = texColor.a * BaseColorFactor.a;
    float coverage = 1;
    if (alphaMask)
    {
        // A soft step one pixel wide becomes the number of samples a leaf covers.
        coverage = saturate((effectiveAlpha - EmissiveAndAlphaCutoff.w) / max(fwidth(effectiveAlpha), 1e-4f) + 0.5f);
        clip(coverage - 0.01f);
    }

    float3 geomNormal = normalize(input.WorldNormal);
    if (!doubleSided && !isFrontFace) discard;
    if (doubleSided && !isFrontFace)
    {
        geomNormal = -geomNormal;
    }

    // glTF 2.0 ORM channel convention: R = Ambient Occlusion (only when linked), G = Roughness, B = Metallic.
    float3 ormSample = OrmTexture.Sample(AnisotropicWrapSampler, input.TexCoord).rgb;
    float3 normalSample = NormalTexture.Sample(AnisotropicWrapSampler, input.TexCoord).xyz * 2.0f - 1.0f;
    float ao = hasOrmAo ? lerp(1.0f, ormSample.r, saturate(MetallicRoughnessAoNormalScale.z)) : 1.0f;

    Surface surface;
    surface.Albedo = texColor.rgb;
    surface.Roughness = ormSample.g * MetallicRoughnessAoNormalScale.y;
    surface.Metallic = saturate(ormSample.b * MetallicRoughnessAoNormalScale.x);
    if (paving)
    {
        PaveRoad(surface.Albedo, surface.Roughness, normalSample, input.TexCoord, input.WorldPosition.xz, input.Color.a);
    }
    surface.Albedo *= BaseColorFactor.rgb * input.Color.rgb;
    surface.Scatter = 0;
    if (SurfaceEffects.x > 0)
    {
        Weather(surface.Albedo, surface.Roughness, input.WorldPosition, geomNormal);
    }
    surface.Roughness = clamp(surface.Roughness, 0.05f, 1.0f);

    // Reconstruct tangent-space normal safely (works with RGB normal maps and 2-channel maps).
    normalSample.xy *= MetallicRoughnessAoNormalScale.w;
    normalSample.z = sqrt(saturate(1.0f - dot(normalSample.xy, normalSample.xy)));
    float3 tangent = input.WorldTangent.xyz - geomNormal * dot(input.WorldTangent.xyz, geomNormal);
    float tangentLen = length(tangent);
    surface.Normal = geomNormal;
    if (tangentLen > 1e-4f && abs(input.WorldTangent.w) > 0.5f)
    {
        tangent /= tangentLen;
        float3 bitangent = cross(geomNormal, tangent) * input.WorldTangent.w;
        surface.Normal = normalize(
            tangent * normalSample.x +
            bitangent * normalSample.y +
            geomNormal * normalSample.z);
    }

    if ((MaterialFlags.x & 16u) != 0u)
    {
        LightLikeSkin(surface);
    }
    surface.Roughness = RoughnessFromAfar(surface.Roughness, surface.Normal);

    float3 sunDir = normalize(SunDirectionAndAmbient.xyz);
    bool roofed = false;
    for (uint r = 0; r < LampCount.x; ++r)
    {
        roofed = roofed || (Lamps[r].Position.w < 1.5f && all(input.WorldPosition > Lamps[r].RoomMin.xyz) && all(input.WorldPosition < Lamps[r].RoomMax.xyz));
    }
    if (WETNESS + SNOW > 0 && !roofed)
    {
        Soak(surface, input.WorldPosition, geomNormal);
    }

    float3 fromEye = input.WorldPosition - CameraWorldPositionAndMaxFog.xyz;
    float eyeDistance = length(fromEye);
    float3 viewDir = -fromEye / eyeDistance;
    float visibility = SunVisibility(input.WorldPosition, geomNormal, sunDir);
    float3 direct = Shade(surface, viewDir, sunDir) * SunColor.rgb * (3.25f * visibility);

    bool indoors;
    float warmth;
    direct += LampLight(surface, input.WorldPosition, viewDir, indoors, warmth);

    // Two hemispheres approximate diffuse sky and reflected desert light without an environment cube.
    // Indoors the lamps' bounce replaces the sky.
    float3 ground = indoors ? lerp(float3(0.17f, 0.18f, 0.20f), float3(0.30f, 0.24f, 0.17f), warmth) : float3(0.84f, 0.66f, 0.50f);
    float3 sky = indoors ? lerp(float3(0.17f, 0.20f, 0.24f), float3(0.24f, 0.21f, 0.17f), warmth) : float3(0.86f, 1.06f, 1.38f);
    if (!indoors)
    {
        // Under clouds the light has no colour and comes from everywhere. Snow throws it back up.
        sky = lerp(sky, float3(1.00f, 1.05f, 1.13f), CLOUDS);
        ground = lerp(lerp(ground, float3(0.52f, 0.53f, 0.55f), CLOUDS), float3(0.92f, 0.98f, 1.08f), SNOW);
    }
    float3 f0 = lerp(0.04f, surface.Albedo, surface.Metallic);
    float3 irradiance = lerp(ground, sky, surface.Normal.y * 0.5f + 0.5f);
    if (!indoors)
    {
        // Dust around the sun and the sunlit ground below it make that side of the surroundings brighter. Without this,
        // everything upright in the shade would look flat.
        irradiance *= 1 + 0.45f * dot(surface.Normal.xz, normalize(sunDir.xz + 1e-4f));
    }
    float3 mirrored = reflect(-viewDir, surface.Normal);
    float3 reflection = lerp(ground, sky, mirrored.y * 0.5f + 0.5f);
    if (surface.Roughness < 0.3f && !indoors)
    {
        // Window panes mirror the real sky and a dark skyline instead of one flat colour.
        reflection = lerp(ground * 0.55f, SkyLight(mirrored, sunDir) * 1.8f, smoothstep(0.02f, 0.16f, mirrored.y));
    }
    float3 indirect = (irradiance * surface.Albedo * (1 - surface.Metallic)
                       + reflection * ReflectSurroundings(f0, surface.Roughness, saturate(dot(surface.Normal, viewDir))))
                    * SunDirectionAndAmbient.w * ao;
    float3 emissive = EmissiveTexture.Sample(AnisotropicWrapSampler, input.TexCoord).rgb * EmissiveAndAlphaCutoff.xyz;

    float distanceRatio = eyeDistance / max(1, FogColorAndDistance.w);
    float fog = min(1 - exp(-distanceRatio * distanceRatio * 2.1f), CameraWorldPositionAndMaxFog.w);
    float3 color = lerp(indirect + direct + emissive, HazeLight(-viewDir, sunDir), fog);
    color = lerp(color, HazeLight(-viewDir, sunDir) * 1.12f, SunlitDust(input.WorldPosition, eyeDistance, input.ClipPosition.xy));
    return float4(EncodeDisplay(color), coverage);
}

struct SkyInput
{
    float4 ClipPosition : SV_POSITION;
    float3 Direction    : TEXCOORD0;
};

// A cube around the eye, drawn at the far plane behind everything else.
SkyInput VSSky(uint vertexId : SV_VertexID)
{
    static const uint FACES[36] = {
        0,1,3, 0,3,2, 4,6,7, 4,7,5, 0,4,5, 0,5,1,
        2,3,7, 2,7,6, 0,2,6, 0,6,4, 1,5,7, 1,7,3 };
    uint corner = FACES[vertexId];
    SkyInput output;
    output.Direction = float3(corner & 1u, (corner >> 1) & 1u, corner >> 2) * 2.0f - 1.0f;
    output.ClipPosition = mul(float4(CameraWorldPositionAndMaxFog.xyz + output.Direction * 10.0f, 1), ViewProjection);
    output.ClipPosition.z = output.ClipPosition.w;
    return output;
}

float4 PSSky(SkyInput input) : SV_TARGET
{
    float3 direction = normalize(input.Direction);
    float3 sun = normalize(SunDirectionAndAmbient.xyz);
    float3 color = direction.y > 0.03f ? SkyLight(direction, sun) : HazeLight(direction, sun);
    float cosine = dot(direction, sun);
    // The real disc is half a degree wide. A soft rim stands in for glare on a display that cannot glow.
    color += SunColor.rgb * (smoothstep(0.99990f, 0.99997f, cosine) * 8.0f + 0.35f * pow(saturate(cosine), 900.0f));
    // Half a display step of noise hides the bands of a smooth gradient in eight bits.
    return float4(EncodeDisplay(color) + (Hash(input.ClipPosition.xy) - 0.5f) / 255.0f, 1);
}

#include "../Effects/Sprites.hlsli"
