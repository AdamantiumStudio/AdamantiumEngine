// The linear frame brought to the screen: its glow, a chain of ever smaller copies blurred and added back up (Jimenez,
// "Next Generation Post Processing in Call of Duty: Advanced Warfare", 2014), and the AgX tone curve.

#include "Includes/ColorSpaces.fxh"
#include "Includes/FullscreenTriangle.fxh"

// Clamped to the edge, so neither the glow nor its copies bring in the opposite edge.
SamplerState edgeSampler;
// Every texture of the resource heap - or of the shared texture set - by its slot there.
[[vk::binding(0, 1)]]
Texture2D pictures[];

// The picture a glow step reads, in pictures.
uint GlowSource;
// xy: one over the size of the target drawn, zw: one over the size of the source read.
float4 GlowStep;
// The linear frame - of one sample in pictures for ToneMap, of more bound apart for ToneMapSamples, as the shared table
// holds plain textures only - and its glow in pictures, which a share of 0 leaves out.
uint SceneLight;
Texture2DMS<float4> SceneSamples;
uint SceneLightSamples;
uint Glow;
// x: what the light is multiplied by before the curve, y: the share of the glow, z: what the glow is divided by - the
// copies it sums - w unused.
float4 ToneMapping;
// One over the size of the frame.
float2 FrameStep;

float3 GlowAt(float2 uv)
{
    // A single bright pixel would flicker as it moves across the smaller copies: its light is held to a ceiling.
    return min(pictures[NonUniformResourceIndex(GlowSource)].Sample(edgeSampler, uv).rgb, 64.0f);
}

// A copy half the size, from 13 taps of the one before it, weighted so no pattern of the bigger one shows through.
[shader("fragment")]
float4 GlowDown_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    float2 uv = input.position.xy * GlowStep.xy;
    float2 t = GlowStep.zw;
    float3 a = GlowAt(uv + t * float2(-2.0f, -2.0f));
    float3 b = GlowAt(uv + t * float2(0.0f, -2.0f));
    float3 c = GlowAt(uv + t * float2(2.0f, -2.0f));
    float3 d = GlowAt(uv + t * float2(-2.0f, 0.0f));
    float3 e = GlowAt(uv);
    float3 f = GlowAt(uv + t * float2(2.0f, 0.0f));
    float3 g = GlowAt(uv + t * float2(-2.0f, 2.0f));
    float3 h = GlowAt(uv + t * float2(0.0f, 2.0f));
    float3 i = GlowAt(uv + t * float2(2.0f, 2.0f));
    float3 j = GlowAt(uv + t * float2(-1.0f, -1.0f));
    float3 k = GlowAt(uv + t * float2(1.0f, -1.0f));
    float3 l = GlowAt(uv + t * float2(-1.0f, 1.0f));
    float3 m = GlowAt(uv + t * float2(1.0f, 1.0f));
    float3 down = e * 0.125f + (a + c + g + i) * 0.03125f + (b + d + f + h) * 0.0625f + (j + k + l + m) * 0.125f;
    return float4(down, 1.0f);
}

// The smaller copy, blurred by a 3 x 3 tent, added to the one twice its size.
[shader("fragment")]
float4 GlowUp_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    float2 uv = input.position.xy * GlowStep.xy;
    float2 t = GlowStep.zw;
    float3 corners = GlowAt(uv + t * float2(-1.0f, -1.0f)) + GlowAt(uv + t * float2(1.0f, -1.0f))
                     + GlowAt(uv + t * float2(-1.0f, 1.0f)) + GlowAt(uv + t * float2(1.0f, 1.0f));
    float3 sides = GlowAt(uv + t * float2(0.0f, -1.0f)) + GlowAt(uv + t * float2(-1.0f, 0.0f))
                   + GlowAt(uv + t * float2(1.0f, 0.0f)) + GlowAt(uv + t * float2(0.0f, 1.0f));
    return float4((GlowAt(uv) * 4.0f + sides * 2.0f + corners) / 16.0f, 0.0f);
}

// One sample of the frame as the screen shows it, premultiplied by how much the scene covers it: the light of what
// covers it through the curve, then by its share; where nothing covers it, its glow over what is behind.
float4 OnScreen(float4 held, float3 glow, float share)
{
    float coverage = saturate(held.a);
    float3 covered = held.a > 0.0f ? held.rgb / held.a : 0.0f;
    float3 overScene = Srgb(Agx(lerp(covered, glow, share) * ToneMapping.x));
    float3 overBehind = Srgb(Agx(glow * share * ToneMapping.x));
    return float4(overScene * coverage + overBehind * (1.0f - coverage), coverage);
}

float3 GlowOver(FULLSCREEN_PIXEL input)
{
    return pictures[NonUniformResourceIndex(Glow)].Sample(edgeSampler, input.position.xy * FrameStep).rgb / ToneMapping.z;
}

[shader("fragment")]
float4 Frame_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    float4 held = pictures[NonUniformResourceIndex(SceneLight)].Load(int3(int2(input.position.xy), 0));
    return OnScreen(held, GlowOver(input), ToneMapping.y);
}

// A frame that holds the screen's colors already, as it is: one not of high dynamic range, drawn apart to be smoothed.
[shader("fragment")]
float4 PlainFrame_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    float4 held = pictures[NonUniformResourceIndex(SceneLight)].Load(int3(int2(input.position.xy), 0));
    return float4(held.rgb, saturate(held.a));
}

// The frame as the screen shows it, each of a pixel's samples through the curve before they are averaged: a bright bar
// over a quarter of a pixel gives it a quarter of its white, not its light shared out and then brightened, which makes
// a thin bright line thicken and thin as it moves across the pixels.
[shader("fragment")]
float4 FrameSamples_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    float3 glow = GlowOver(input);
    int2 pixel = int2(input.position.xy);
    float4 sum = 0.0f;
    for (uint i = 0; i < SceneLightSamples; i++)
    {
        sum += OnScreen(SceneSamples.Load(pixel, i), glow, ToneMapping.y);
    }

    return sum / SceneLightSamples;
}

technique ToneMap
{
    pass GlowDown
    {
        VertexShader = Fullscreen_VS;
        PixelShader = GlowDown_PS;
    }

    pass GlowUp
    {
        VertexShader = Fullscreen_VS;
        PixelShader = GlowUp_PS;
    }

    pass Frame
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Frame_PS;
    }

    pass FrameSamples
    {
        VertexShader = Fullscreen_VS;
        PixelShader = FrameSamples_PS;
    }

    pass PlainFrame
    {
        VertexShader = Fullscreen_VS;
        PixelShader = PlainFrame_PS;
    }
}
