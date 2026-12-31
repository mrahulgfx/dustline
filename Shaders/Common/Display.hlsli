// From linear light to the pixels of the swap chain. Everything drawn into it has to pass through here.

#ifndef DUSTLINE_DISPLAY_HLSLI
#define DUSTLINE_DISPLAY_HLSLI

float3 EncodeDisplay(float3 linearColor)
{
    // Hazy light is a little dimmer. Much less, and guards in the shade are hard to see.
    linearColor *= 0.9f;
    // Lift what lies in the dark without washing out sunlit sand.
    float luminance = dot(linearColor, float3(0.2126f, 0.7152f, 0.0722f));
    float3 c = max(0, linearColor * (1 + 1.15f * exp(-18 * luminance)));
    // ACES fitted shoulder followed by the sRGB transfer function for the UNorm swap chain.
    c = saturate((c * (2.51f * c + 0.03f)) / (c * (2.43f * c + 0.59f) + 0.14f));
    return lerp(c * 12.92f, 1.055f * pow(c, 1.0f / 2.4f) - 0.055f, step(0.0031308f, c));
}

#endif
