// One analytic atmosphere for the sky, the haze over distant ground and the light from above, so that the
// horizon never shows a seam. Single scattering with exponential optical depth: no lookup textures.

#ifndef DUSTLINE_ATMOSPHERE_HLSLI
#define DUSTLINE_ATMOSPHERE_HLSLI

static const float3 RAYLEIGH_DEPTH = float3(0.046f, 0.108f, 0.265f);  // clear air, looking straight up
static const float3 DUST_DEPTH = float3(0.090f, 0.082f, 0.068f);      // desert dust reddens slightly
static const float DUST_ANISOTROPY = 0.74f;

// Relative air mass, finite at the horizon.
float AirMass(float up)
{
    return 1.0f / (max(up, 0.0f) + 0.09f);
}

float3 SkyRadiance(float3 direction, float3 sun)
{
    float3 depth = RAYLEIGH_DEPTH + DUST_DEPTH;
    float3 sunlight = exp(-depth * AirMass(sun.y) * 0.8f);
    float mu = dot(direction, sun);
    float g = DUST_ANISOTROPY;
    float rayleighPhase = 0.75f * (1.0f + mu * mu);
    float dustPhase = 0.35f + 0.22f * (1.0f - g * g) / pow(max(1.0f + g * g - 2.0f * g * mu, 1e-3f), 1.5f);
    float3 scattered = (RAYLEIGH_DEPTH * rayleighPhase + DUST_DEPTH * dustPhase) / depth;
    return sunlight * scattered * (1.0f - exp(-depth * AirMass(direction.y))) * 1.2f;
}

// Haze takes the colour of the sky low on the horizon in the same direction.
float3 HazeRadiance(float3 viewDirection, float3 sun)
{
    float3 low = normalize(float3(viewDirection.x, clamp(viewDirection.y, 0.03f, 1.0f), viewDirection.z));
    return SkyRadiance(low, sun);
}

#endif
