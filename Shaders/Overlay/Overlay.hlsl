// The HUD and the menus: flat shapes and letters in pixels, over the finished picture.
// Colours are display values already, so they do not pass through EncodeDisplay.

// Match Dustline.Engine.Rendering.OverlayKind.
#define KIND_SHAPE 0u
#define KIND_GLYPH 1u
#define KIND_TRIANGLE 2u
#define KIND_PICTURE 3u
#define KIND_GRADIENT 4u
#define KIND_FALL 5u
#define KIND_SCOPE 6u

cbuffer Screen : register(b0)
{
    uint ScreenWidth;
    uint ScreenHeight;
};

// Match Dustline.Engine.Rendering.OverlayQuad.
struct Quad
{
    float2 Middle;
    float2 Half;
    float4 Picture;
    float4 Color;
    float CornerRadius;
    float Border;
    float Turn;
    uint Kind;
};

StructuredBuffer<Quad> Quads : register(t0);
Texture2D<float4> Letters : register(t1);
SamplerState LinearClamp : register(s0);

struct OverlayInput
{
    float4 ClipPosition : SV_POSITION;
    float2 FromMiddle   : TEXCOORD0;    // pixels, before the turn
    float2 Uv           : TEXCOORD1;
    nointerpolation uint Index : TEXCOORD2;
};

OverlayInput VSOverlay(uint vertexId : SV_VertexID, uint instanceId : SV_InstanceID)
{
    static const float2 CORNERS[6] = { {-1,-1}, {1,-1}, {1,1}, {-1,-1}, {1,1}, {-1,1} };
    Quad quad = Quads[instanceId];
    float2 corner = CORNERS[vertexId];
    // One pixel more on every side leaves room for the soft edge.
    float2 local = corner * (quad.Half + (quad.Kind == KIND_SHAPE || quad.Kind == KIND_TRIANGLE ? 1 : 0));
    float s, c;
    sincos(quad.Turn, s, c);
    float2 pixel = quad.Middle + float2(local.x * c - local.y * s, local.x * s + local.y * c);

    OverlayInput output;
    output.ClipPosition = float4(pixel.x * 2 / ScreenWidth - 1, 1 - pixel.y * 2 / ScreenHeight, 0, 1);
    output.FromMiddle = local;
    // A gradient has no place on the sheet and runs over its own area.
    float4 place = quad.Kind >= KIND_GRADIENT ? float4(0, 0, 1, 1) : quad.Picture;
    output.Uv = lerp(place.xy, place.zw, corner * 0.5f + 0.5f);
    output.Index = instanceId;
    return output;
}

float4 PSOverlay(OverlayInput input) : SV_TARGET
{
    Quad quad = Quads[input.Index];
    float cover;
    if (quad.Kind == KIND_PICTURE)
    {
        float4 color = Letters.SampleLevel(LinearClamp, input.Uv, 0) * quad.Color;
        return float4(saturate(color.rgb) * color.a, color.a);
    }

    if (quad.Kind == KIND_SCOPE)
    {
        // The edge of a lens is soft: 3.5 hundredths of the height.
        float edge = saturate((length(input.FromMiddle) - quad.CornerRadius) / (quad.Half.y * 0.07f));
        cover = edge * edge;
    }
    else if (quad.Kind >= KIND_GRADIENT)
    {
        cover = lerp(quad.CornerRadius, quad.Border, quad.Kind == KIND_FALL ? input.Uv.y : input.Uv.x);
    }
    else if (quad.Kind == KIND_GLYPH)
    {
        cover = Letters.SampleLevel(LinearClamp, input.Uv, 0).a;
    }
    else
    {
        float2 p = input.FromMiddle;
        float outside;
        if (quad.Kind == KIND_TRIANGLE)
        {
            float side = abs(p.x) - quad.Half.x * (p.y + quad.Half.y) / (2 * quad.Half.y);
            outside = max(side * 0.9f, p.y - quad.Half.y);
        }
        else
        {
            float2 corner = abs(p) - quad.Half + quad.CornerRadius;
            outside = length(max(corner, 0)) + min(max(corner.x, corner.y), 0) - quad.CornerRadius;
        }

        cover = saturate(0.5f - outside);
        if (quad.Border > 0)
        {
            cover *= saturate(outside + quad.Border + 0.5f);
        }

        if (quad.Picture.z > 0)
        {
            cover *= saturate(quad.Picture.z - distance(input.ClipPosition.xy, quad.Picture.xy) + 0.5f);
        }
    }

    cover *= quad.Color.a;
    return float4(quad.Color.rgb * cover, cover);
}
