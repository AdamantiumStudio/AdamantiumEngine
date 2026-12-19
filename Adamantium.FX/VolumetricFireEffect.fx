// Fire as a volume of rising, warped noise cut to a flame's shape: each pixel of a box marches its ray through it,
// adding up the light of the heat it passes, white where hottest, then yellow, orange and a deep red.

float4x4 World;             // the box, a unit cube about its middle, as placed in the view's world
float4x4 ViewProjection;
float3 Camera;              // where the eye is in the box's own space
float3 Size;                // the box's size in meters as seen
uint Inside;                // 1 while the eye is in the box or close by: only the far faces are marched from
float Time;                 // in seconds
float RiseSpeed;            // how fast the flame rises, in meters a second
float NoiseScale;           // how many of the noise's cells there are a meter
uint Detail;                // how many layers of noise, each finer
float Turbulence;           // how much the flame is warped by noise of its own
float Brightness;
uint Seed;
Texture3D<float4> NoiseVolume;   // smooth noise repeating every way, NoiseCells of its cells across
SamplerState NoiseSampler;

static const uint Steps = 32;
static const float NoiseCells = 16.0f;
static const float NoiseTexelsPerCell = 4.0f;
static const float Opacity = 14.0f; // how much a meter of the hottest flame hides of what lies behind it

struct FirePixel
{
    float4 Position : SV_Position;
    float3 InBox : TEXCOORD0;   // where on the box's face, in its own space
};

static const float3 CubeCorners[8] =
{
    float3(-0.5f, -0.5f, -0.5f), float3(0.5f, -0.5f, -0.5f), float3(-0.5f, 0.5f, -0.5f), float3(0.5f, 0.5f, -0.5f),
    float3(-0.5f, -0.5f, 0.5f), float3(0.5f, -0.5f, 0.5f), float3(-0.5f, 0.5f, 0.5f), float3(0.5f, 0.5f, 0.5f)
};

// The cube's twelve triangles, each face wound the same way seen from outside.
static const uint CubeIndices[36] =
{
    0, 2, 1, 1, 2, 3,   4, 5, 6, 5, 7, 6,   0, 1, 4, 1, 5, 4,
    2, 6, 3, 3, 6, 7,   0, 4, 2, 2, 4, 6,   1, 3, 5, 3, 7, 5
};

[shader("vertex")]
FirePixel FireVS(uint vertexId : SV_VertexID)
{
    float3 corner = CubeCorners[CubeIndices[vertexId]];
    FirePixel pixel;
    pixel.Position = mul(mul(float4(corner, 1), World), ViewProjection);
    pixel.InBox = corner;
    return pixel;
}

uint Hash(uint value)
{
    value ^= value >> 16;
    value *= 0x7feb352du;
    value ^= value >> 15;
    value *= 0x846ca68bu;
    value ^= value >> 16;
    return value;
}

// Smooth noise in three dimensions, in [0, 1]: one read of the volume, which repeats every NoiseCells.
float Noise(float3 at)
{
    return NoiseVolume.SampleLevel(NoiseSampler, at * (1.0f / NoiseCells), 0).x;
}

// The flame's shape at a point: its outline, base, moved out or in by spread times layers of noise, each twice as
// fine and half as strong. Layers stop once the rest could not change what the shape gives: fully lit or dark.
// A layer finer than a pixel, footprint meters across, fades to its average: it would show only as flicker.
float Shape(float3 at, uint count, float base, float spread, float footprint)
{
    // How many of the volume's texels the first layer puts in a pixel: each finer layer twice as many.
    float texels = footprint * NoiseScale * NoiseTexelsPerCell;
    float weight = 1.0f - exp2(-float(count));
    float sum = 0;
    float strength = 0.5f;
    // Each seed reads the volume from a place of its own.
    at += float3(Hash(Seed), Hash(Seed ^ 0x9e3779b9u), Hash(Seed ^ 0x7f4a7c15u)) * (NoiseCells / 4294967296.0f);
    for (uint i = 0; i < count; i++)
    {
        float fade = saturate(2.0f - log2(max(texels, 1e-6f)));
        if (fade <= 0.0f)
        {
            // This layer and every finer one at their average.
            sum += (strength * 2.0f - exp2(-float(count))) * 0.5f;
            break;
        }

        sum += lerp(0.5f, Noise(at), fade) * strength;
        strength *= 0.5f;
        texels *= 2.03f;
        float rest = strength * 2.0f - exp2(-float(count));
        float lowest = base + (sum / weight - 0.5f) * 2.0f * spread;
        float highest = lowest + rest / weight * 2.0f * spread;
        // At a third or more the flame is at its full heat; at or below nothing, it is not lit at all.
        if (lowest >= 1.0f / 3.0f || highest <= 0.0f)
        {
            return lowest;
        }

        at = at * 2.03f + float3(17.1f, 31.7f, 5.3f);
    }

    return base + (sum / weight - 0.5f) * 2.0f * spread;
}

// How hot the flame is at a point of the box, in [0, 1]: noise rising with time, warped, cut to a fire's shape.
float Heat(float3 inBox, float footprint)
{
    // The world's up is -Y: the base is the box's +Y face.
    float height = 0.5f - inBox.y;
    float across = length(inBox.xz * 2.0f);
    float reach = 0.8f * pow(saturate(1.0f - height), 0.8f) * smoothstep(-0.1f, 0.15f, height);
    // Gone before the box's faces, so no tongue is ever cut flat by them: the box only bounds the march.
    float side = max(abs(inBox.x), abs(inBox.z));
    float inside = smoothstep(0.5f, 0.36f, side) * smoothstep(0.0f, 0.12f, height) * smoothstep(1.0f, 0.78f, height);
    float spread = 1.3f * (0.3f + 0.9f * height);
    // Where even the strongest noise could not light it, no noise is worked out at all.
    if (inside <= 0.0f || reach - across + spread <= 0.0f)
    {
        return 0.0f;
    }

    // The noise's cells drawn out upward, so the flame tears into tall tongues rather than round puffs.
    float3 meters = inBox * Size * float3(1.0f, 0.5f, 1.0f);
    float3 at = (meters + float3(0, Time * RiseSpeed * 0.5f, 0)) * NoiseScale;
    // Warped sideways by slower noise of its own, the flame curls and licks instead of only sliding up.
    float3 slow = at * 0.5f + float3(0, Time * 0.4f, 0);
    float2 warp = float2(Noise(slow), Noise(slow + float3(7.3f, 0, 2.1f))) - 0.5f;
    // Rounded at its foot, widest a little above it, narrowing to the tips.
    float shape = Shape(at + float3(warp.x, 0, warp.y) * Turbulence * 2.0f, clamp(Detail, 1u, 8u), reach - across, spread, footprint);
    float flame = smoothstep(0.0f, 0.04f, shape);
    // Hottest deep inside and low down, cooling toward its edges and as it rises.
    return 0.9f * flame * saturate(shape * 3.0f) * saturate(1.15f - height * 1.2f) * inside;
}

// The light of heat in [0, 1], in linear light: a deep red, orange, yellow, then white where it is hottest.
float3 Glow(float heat)
{
    float3 red = float3(0.5f, 0.008f, 0.0f);
    float3 orange = float3(1.0f, 0.1f, 0.003f);
    float3 yellow = float3(1.0f, 0.42f, 0.04f);
    float3 white = float3(1.0f, 0.85f, 0.55f);
    float3 color = heat < 0.5f ? lerp(red, orange, heat / 0.5f)
        : heat < 0.85f ? lerp(orange, yellow, (heat - 0.5f) / 0.35f)
        : lerp(yellow, white, (heat - 0.85f) / 0.15f);
    return color * heat * heat * 1.5f;
}

// Where the ray enters the box and leaves it, along its way.
float2 Through(float3 from, float3 way)
{
    float3 inverse = 1.0f / way;
    float3 near = (-0.5f - from) * inverse;
    float3 far = (0.5f - from) * inverse;
    float3 low = min(near, far);
    float3 high = max(near, far);
    return float2(max(max(max(low.x, low.y), low.z), 0.0f), min(min(high.x, high.y), high.z));
}

[shader("fragment")]
float4 FirePS(FirePixel pixel) : SV_TARGET
{
    float3 way = normalize(pixel.InBox - Camera);
    // How many meters a pixel spans for each meter of the box along the ray: worked out before any pixel is let go.
    float pixelSpread = max(length(ddx(way)), length(ddy(way))) * max(max(Size.x, Size.y), Size.z);
    float2 span = Through(Camera, way);
    // Both faces are drawn and one is marched from: where the ray enters it, or near and inside, where it leaves.
    bool farFace = dot(pixel.InBox - Camera, way) > (span.x + span.y) * 0.5f;
    if (span.y <= span.x || farFace != (Inside != 0))
    {
        discard;
    }

    float stride = (span.y - span.x) / Steps;
    // Each pixel starts its march a little apart, so the steps do not show as bands.
    float jitter = Hash(uint(pixel.Position.x) * 1973u + uint(pixel.Position.y) * 9277u) * (1.0f / 4294967296.0f);
    float meters = length(way * Size) * stride;
    float3 light = 0;
    // How much of what lies farther on still shows through what the ray has passed: the nearer flame hides the farther.
    float through = 1;
    for (uint i = 0; i < Steps && through > 0.01f; i++)
    {
        float3 at = Camera + way * (span.x + (i + jitter) * stride);
        float heat = Heat(at, pixelSpread * (span.x + (i + jitter) * stride));
        if (heat > 0.002f)
        {
            float passed = exp(-heat * Opacity * meters);
            light += Glow(heat) * (1 - passed) / max(heat * Opacity, 1e-4f) * through;
            through *= passed;
        }
    }

    light *= Brightness;
    // Added to what is behind it; its coverage summed too, so a frame that keeps its coverage in alpha counts it.
    return float4(light, 1 - through);
}

technique Fire
{
    pass Draw
    {
        VertexShader = FireVS;
        PixelShader = FirePS;
    }
}
