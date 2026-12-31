// Smooth value noise in [0, 1] for breaking up tiled surfaces.

#ifndef DUSTLINE_NOISE_HLSLI
#define DUSTLINE_NOISE_HLSLI

float Hash(float2 cell)
{
    float3 p = frac(float3(cell.xyx) * 0.1031f);
    p += dot(p, p.yzx + 33.33f);
    return frac((p.x + p.y) * p.z);
}

float Noise(float2 p)
{
    float2 cell = floor(p);
    float2 t = frac(p);
    t = t * t * (3.0f - 2.0f * t);
    return lerp(
        lerp(Hash(cell), Hash(cell + float2(1, 0)), t.x),
        lerp(Hash(cell + float2(0, 1)), Hash(cell + float2(1, 1)), t.x),
        t.y);
}

#endif
