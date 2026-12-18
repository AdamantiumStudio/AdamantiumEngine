// Fire as a volume of noise: a box is drawn, and each pixel marches its ray through the box, adding up the light of the
// flame it passes. The flame is three dimensional noise rising with time and warped by noise of its own, cut to the
// shape of a fire - wide at its base, torn into tongues above - and lit by its heat: white and yellow where it is
// hottest, orange, then a deep red as it cools and fades.

float4x4 World;             // the box, a unit cube about its middle, as placed in the view's world
float4x4 ViewProjection;
float3 Camera;              // where the eye is in the box's own space
float3 Size;                // the box's size in meters
float Time;                 // in seconds
float RiseSpeed;            // how fast the flame rises, in meters a second
float NoiseScale;           // how many of the noise's cells there are a meter
uint Detail;                // how many layers of noise, each finer
float Turbulence;           // how much the flame is warped by noise of its own
float Brightness;
uint Seed;

static const uint Steps = 64;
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

float Corner(int3 cell)
{
    uint h = Hash(asuint(cell.x) + Hash(asuint(cell.y) + Hash(asuint(cell.z) + Seed)));
    return h * (1.0f / 4294967296.0f);
}

// Smooth noise in three dimensions, in [0, 1].
float Noise(float3 at)
{
    int3 cell = int3(floor(at));
    float3 part = at - floor(at);
    float3 s = part * part * part * (part * (part * 6.0f - 15.0f) + 10.0f);
    float x00 = lerp(Corner(cell), Corner(cell + int3(1, 0, 0)), s.x);
    float x10 = lerp(Corner(cell + int3(0, 1, 0)), Corner(cell + int3(1, 1, 0)), s.x);
    float x01 = lerp(Corner(cell + int3(0, 0, 1)), Corner(cell + int3(1, 0, 1)), s.x);
    float x11 = lerp(Corner(cell + int3(0, 1, 1)), Corner(cell + int3(1, 1, 1)), s.x);
    return lerp(lerp(x00, x10, s.y), lerp(x01, x11, s.y), s.z);
}

// Layers of noise, each twice as fine and half as strong, in about [0, 1].
float Layers(float3 at, uint count)
{
    float sum = 0;
    float strength = 0.5f;
    float weight = 0;
    for (uint i = 0; i < count; i++)
    {
        sum += Noise(at) * strength;
        weight += strength;
        at = at * 2.03f + float3(17.1f, 31.7f, 5.3f);
        strength *= 0.5f;
    }

    return sum / max(weight, 1e-4f);
}

// How hot the flame is at a point of the box, in [0, 1]: noise rising with time, warped, cut to a fire's shape.
float Heat(float3 inBox)
{
    float height = inBox.y + 0.5f;
    // The noise's cells drawn out upward, so the flame tears into tall tongues rather than round puffs.
    float3 meters = inBox * Size * float3(1.0f, 0.5f, 1.0f);
    float3 at = (meters - float3(0, Time * RiseSpeed * 0.5f, 0)) * NoiseScale;
    // Warped by slower noise of its own, the flame curls and licks instead of only sliding up.
    float3 slow = at * 0.5f + float3(0, Time * 0.4f, 0);
    float3 warp = float3(Layers(slow, 2), Layers(slow + float3(7.3f, 0, 2.1f), 2), Layers(slow + float3(3.7f, 0, 9.2f), 2));
    float noise = Layers(at + (warp - 0.5f) * Turbulence * 2.0f, clamp(Detail, 1u, 8u));
    // Rounded at its foot, widest a little above it, narrowing to the tips.
    float across = length(inBox.xz * 2.0f);
    float reach = 0.8f * pow(saturate(1.0f - height), 0.8f) * smoothstep(-0.1f, 0.15f, height);
    float shape = reach - across + (noise - 0.5f) * 2.6f * (0.3f + 0.9f * height);
    float flame = smoothstep(0.0f, 0.04f, shape);
    // Hottest deep inside and low down, cooling toward its edges and as it rises.
    return 0.9f * flame * saturate(shape * 3.0f) * saturate(1.15f - height * 1.2f);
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
    float2 span = Through(Camera, way);
    // Both faces are drawn: the eye outside, only where its ray enters is marched from, the far face let go.
    if (span.y <= span.x || dot(pixel.InBox - Camera, way) > span.x + 1e-3f && span.x > 0)
    {
        discard;
    }

    float step = (span.y - span.x) / Steps;
    // Each pixel starts its march a little apart, so the steps do not show as bands.
    float jitter = Hash(uint(pixel.Position.x) * 1973u + uint(pixel.Position.y) * 9277u) * (1.0f / 4294967296.0f);
    float meters = length(way * Size) * step;
    float3 light = 0;
    // How much of what lies farther on still shows through what the ray has passed: the nearer flame hides the farther.
    float through = 1;
    for (uint i = 0; i < Steps && through > 0.01f; i++)
    {
        float3 at = Camera + way * (span.x + (i + jitter) * step);
        float heat = Heat(at);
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
