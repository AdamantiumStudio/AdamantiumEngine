// The band round what a mask holds, drawn over the frame: the mask is drawn once, whatever it is of, and the band is found
// pixel by pixel.

#include "Includes/FullscreenTriangle.fxh"

// Clamped to the edge, so what reaches past one side of the frame has no band on the other.
SamplerState edgeSampler;
// Every texture of the resource heap - or of the shared texture set - by its slot there.
[[vk::binding(0, 1)]]
Texture2D pictures[];

// What is outlined, white, in pictures; how much of a pixel it covers in between.
uint Mask;
// xy: one over the size of the mask, zw: the band's width, in its shares.
float4 Reach;
float4 BandColor;

static const uint Directions = 16;

float MaskAt(float2 uv)
{
    return pictures[NonUniformResourceIndex(Mask)].SampleLevel(edgeSampler, uv, 0).r;
}

// The most of the mask within the band's width of the pixel: on the circle that far round it, and halfway, so what is
// thinner than the band is not passed over. What the mask covers itself has none.
[shader("fragment")]
float4 Band_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    float2 uv = input.position.xy * Reach.xy;
    float own = MaskAt(uv);
    // Inside what is outlined, most of the frame when it is near, nothing round is looked at.
    if (own >= 1.0f)
    {
        discard;
    }

    float near = 0.0f;
    for (uint i = 0; i < Directions; i++)
    {
        float s, c;
        sincos(i * (6.2831853f / Directions), s, c);
        float2 way = float2(c, s) * Reach.zw;
        near = max(near, MaskAt(uv + way));
        near = max(near, MaskAt(uv + way * 0.5f));
    }

    float band = near * (1.0f - own);
    if (band <= 0.0f)
    {
        discard;
    }

    return float4(BandColor.rgb, BandColor.a * band);
}

technique Outline
{
    pass Band
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Band_PS;
    }
}
