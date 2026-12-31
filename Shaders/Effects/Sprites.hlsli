// Flashes, smoke, tracers, bullet holes and the crosshair: flat quads with procedural pictures, no textures.
// Included by TexturedEnvironment.hlsl, whose root signature they share: t6 holds EffectSprite records instead of
// matrices, which have the same 64 bytes.

#ifndef DUSTLINE_SPRITES_HLSLI
#define DUSTLINE_SPRITES_HLSLI

// Match Dustline.Engine.Rendering.EffectKind.
#define SPRITE_SMOKE 0u
#define SPRITE_GLOW 1u
#define SPRITE_FLASH 2u
#define SPRITE_STREAK 3u
#define SPRITE_HOLE 4u
#define SPRITE_CROSSHAIR 5u
#define SPRITE_VEIL 6u

struct SpriteInput
{
    float4 ClipPosition : SV_POSITION;
    float2 Place        : TEXCOORD0;    // -1..1 across and up
    float4 Color        : COLOR0;
    nointerpolation float Seed : TEXCOORD1;
    nointerpolation uint Kind  : TEXCOORD2;
};

SpriteInput VSSprite(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
{
    static const float2 CORNERS[6] = { {-1,-1}, {1,-1}, {1,1}, {-1,-1}, {1,1}, {-1,1} };
    row_major float4x4 record = InstanceWorlds[instanceId].World;
    SpriteInput output;
    output.Place = CORNERS[vertexId];
    float3 position = record[0].xyz + record[1].xyz * output.Place.x + record[2].xyz * output.Place.y;
    output.ClipPosition = mul(float4(position, 1), ViewProjection);
    output.Color = record[3];
    output.Seed = record[0].w;
    output.Kind = asuint(record[1].w);
    if (output.Kind == SPRITE_CROSSHAIR)
    {
        output.ClipPosition.z = 0;
    }
    if (output.Kind == SPRITE_VEIL)
    {
        output.ClipPosition = float4(output.Place, 0, 1);
    }
    return output;
}

// Premultiplied: what covers has alpha, what only adds light has none.
float4 PSSprite(SpriteInput input) : SV_TARGET
{
    float2 p = input.Place;
    float radius = length(p);
    if (input.Kind == SPRITE_CROSSHAIR)
    {
        return float4(EncodeDisplay(input.Color.rgb) * input.Color.a, input.Color.a);
    }
    if (input.Kind == SPRITE_VEIL)
    {
        float edge = smoothstep(0.55f, 1.35f, length(p));
        float cover = lerp(edge, 1, input.Seed) * input.Color.a;
        return float4(EncodeDisplay(input.Color.rgb) * cover, cover);
    }
    if (input.Kind == SPRITE_SMOKE)
    {
        float ragged = 0.65f * Noise(p * 2.2f + input.Seed) + 0.35f * Noise(p * 5.3f - input.Seed);
        float density = smoothstep(1.0f, 0.15f, radius + 0.55f * ragged) * input.Color.a;
        return float4(EncodeDisplay(input.Color.rgb) * density, density);
    }
    if (input.Kind == SPRITE_HOLE)
    {
        // A clean core, a chipped edge around it, and cracks and dust that fade out quickly.
        float chips = 0.6f * Noise(p * 7.0f + input.Seed) + 0.4f * Noise(p * 17.0f - input.Seed);
        float ragged = radius + 0.5f * (chips - 0.5f);
        float hole = smoothstep(0.27f, 0.21f, ragged);
        float rim = (0.55f * smoothstep(0.55f, 0.35f, ragged) + 0.12f * smoothstep(1.0f, 0.4f, radius)) * (0.5f + chips);
        float alpha = max(hole, rim) * input.Color.a;
        float3 chipped = float3(0.34f, 0.31f, 0.26f);
        return float4(EncodeDisplay(lerp(chipped, input.Color.rgb, hole)) * alpha, alpha);
    }

    float light;
    if (input.Kind == SPRITE_STREAK)
    {
        light = (1 - p.x * p.x) * smoothstep(1.0f, 0.3f, abs(p.y));
    }
    else if (input.Kind == SPRITE_FLASH)
    {
        // Five uneven flames around a hot core.
        float angle = atan2(p.y, p.x);
        float flames = 0.45f + 0.55f * pow(abs(cos(angle * 2.5f + input.Seed)), 3) * (0.6f + 0.4f * Noise(float2(angle * 2, input.Seed)));
        light = smoothstep(flames, 0, radius) + 0.8f * smoothstep(0.35f, 0, radius);
    }
    else
    {
        light = pow(saturate(1 - radius), 2);
    }
    return float4(EncodeDisplay(input.Color.rgb * light) * saturate(light * 1.5f), 0);
}

#endif
