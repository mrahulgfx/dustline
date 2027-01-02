// Light that spills over from what is brighter than the display can show: lamps, flashes, fire, the sun's rim.
// The picture at a quarter of its size keeps only its brightest parts, is blurred twice and added to the picture again.
cbuffer Glow : register(b0) { float2 Step; float Strength; float Unused; };
Texture2D<float4> Source : register(t0);
SamplerState Smooth : register(s0);

struct Corner { float4 Position : SV_POSITION; float2 Place : TEXCOORD0; };

Corner VSGlow(uint id : SV_VertexID)
{
    Corner output;
    output.Place = float2((id << 1) & 2, id & 2);
    output.Position = float4(output.Place * float2(2, -2) + float2(-1, 1), 0, 1);
    return output;
}

float4 PSBright(Corner input) : SV_TARGET
{
    float3 sum = 0;
    [unroll] for (int y = 0; y < 2; ++y)
        [unroll] for (int x = 0; x < 2; ++x)
        {
            float3 color = Source.Sample(Smooth, input.Place + (float2(x, y) * 2 - 1) * Step).rgb;
            // Sunlit sand and snow reach 0.9. Only what runs into white shines.
            sum += color * color * smoothstep(0.93f, 1.0f, max(color.r, max(color.g, color.b)));
        }
    return float4(sum / 4, 1);
}

float4 PSBlur(Corner input) : SV_TARGET
{
    static const float WEIGHTS[6] = { 0.145f, 0.135f, 0.115f, 0.088f, 0.058f, 0.032f };
    float3 sum = Source.Sample(Smooth, input.Place).rgb * WEIGHTS[0];
    [unroll] for (int i = 1; i < 6; ++i)
        sum += (Source.Sample(Smooth, input.Place + Step * (i * 2 - 0.5f)).rgb + Source.Sample(Smooth, input.Place - Step * (i * 2 - 0.5f)).rgb) * WEIGHTS[i];
    return float4(sum, 1);
}

float4 PSAdd(Corner input) : SV_TARGET { return float4(Source.Sample(Smooth, input.Place).rgb * Strength, 0); }
