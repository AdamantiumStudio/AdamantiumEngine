// A scene drawn with one sample a pixel, in another place of the pixel each frame, smoothed by the frames before it:
// each pixel is looked up where it was in the last picture, whose color there is held to what the frame has round the
// pixel, and a little of the frame is added (Karis, "High Quality Temporal Supersampling", 2014).

#include "Includes/FullscreenTriangle.fxh"

SamplerState edgeSampler;
// Every texture of the resource heap - or of the shared texture set - by its slot there.
[[vk::binding(0, 1)]]
Texture2D pictures[];

// The frame's depth, reversed: nought is the farthest.
Texture2D<float> SceneDepth;
// The same of the frame before.
Texture2D<float> PreviousDepth;
// In pictures: the frame's light, how far what moved by itself went since the last frame, and the picture before - or,
// for Sharpen, the one just gathered.
uint SceneLight;
uint OwnMotion;
uint HasOwnMotion;
uint History;
uint HasHistory;
// How many frames the picture before was gathered from, as far as they are counted.
uint GatheredFrames;
// From where a point is in the frame, its shift taken off, to where it was in the last one, in clip space.
float4x4 PreviousFromClip;
// How far the frame is shifted, in clip space.
float2 ClipShift;
// How many times brighter than it is the light is shown.
float Brightness;

// The least of the frame a pixel takes, where nothing about it changed.
static const float LeastShare = 0.035f;
// The same where the picture moves across the pixels: looked up between them it blurs with every frame.
static const float MovedShare = 0.14f;
// How far from the mean of the pixels round it a color may be, in their deviations: where the picture stands, what a
// frame's one sample misses must not be taken for gone.
static const float HeldWithin = 3.0f;
static const float MovedHeldWithin = 1.25f;
// By which share of its depth a surface is another one.
static const float SameWithin = 0.015f;
// The thinnest half of the box a color is held to: over what the pictures round by, or rounding alone counts as far
// out.
static const float ThinnestBox = 0.002f;
static const float SharpenedBy = 0.5f;

float Luminance(float3 color)
{
    return dot(color, float3(0.2126f, 0.7152f, 0.0722f));
}

// Light as bright as it looks, so one bright pixel does not outweigh all round it, and back.
float4 Dimmed(float4 light)
{
    // Neither a number that is none nor an endless one may stay in the pictures for good.
    light = min(max(light, 0.0f), 60000.0f);
    return float4(light.rgb / (1.0f + Luminance(light.rgb) * Brightness), light.a);
}

float4 Undimmed(float4 dimmed)
{
    dimmed = max(dimmed, 0.0f);
    return float4(dimmed.rgb / max(1.0f - Luminance(dimmed.rgb) * Brightness, 1e-3f), dimmed.a);
}

// Brightness apart from color: the box a color is held to is then a close one.
float4 Apart(float4 color)
{
    return float4(dot(color.rgb, float3(0.25f, 0.5f, 0.25f)), dot(color.rgb, float3(0.5f, 0.0f, -0.5f)),
                  dot(color.rgb, float3(-0.25f, 0.5f, -0.25f)), color.a);
}

float4 Together(float4 apart)
{
    float rest = apart.x - apart.z;
    return float4(rest + apart.y, apart.x + apart.z, rest - apart.y, apart.a);
}

// The last picture between its pixels, as sharp as it is (Catmull-Rom by five readings).
float4 HistoryAt(float2 uv, float2 size)
{
    Texture2D history = pictures[NonUniformResourceIndex(History)];
    float2 place = uv * size;
    float2 middle = floor(place - 0.5f) + 0.5f;
    float2 f = place - middle;
    float2 w0 = f * (-0.5f + f * (1.0f - 0.5f * f));
    float2 w1 = 1.0f + f * f * (-2.5f + 1.5f * f);
    float2 w2 = f * (0.5f + f * (2.0f - 1.5f * f));
    float2 w3 = f * f * (-0.5f + 0.5f * f);
    float2 w12 = w1 + w2;
    float2 before = (middle - 1.0f) / size;
    float2 between = (middle + w2 / w12) / size;
    float2 after = (middle + 2.0f) / size;
    float up = w12.x * w0.y;
    float left = w0.x * w12.y;
    float here = w12.x * w12.y;
    float right = w3.x * w12.y;
    float down = w12.x * w3.y;
    float4 sum = history.SampleLevel(edgeSampler, float2(between.x, before.y), 0.0f) * up
        + history.SampleLevel(edgeSampler, float2(before.x, between.y), 0.0f) * left
        + history.SampleLevel(edgeSampler, between, 0.0f) * here
        + history.SampleLevel(edgeSampler, float2(after.x, between.y), 0.0f) * right
        + history.SampleLevel(edgeSampler, float2(between.x, after.y), 0.0f) * down;
    return max(sum / (up + left + here + right + down), 0.0f);
}

// What showed at a place of the last frame where a surface was at this depth. x: 1 when it was another one: something
// nearer hid it, or something farther showed, which counts only where the surface moved by itself, as leaves in the
// wind are drawn over the ground too. y: 1 when something nearer was at most a pixel beside, whose edge the picture has
// here.
float2 AnotherBefore(float2 uv, float2 size, float depth, bool isMoved)
{
    int2 corner = int2(floor(uv * size - 0.5f));
    int2 last = int2(size) - 1;
    float least = 1e9f;
    float most = 0.0f;
    float mostBeside = 0.0f;
    for (int row = -1; row <= 2; row++)
    {
        for (int column = -1; column <= 2; column++)
        {
            float was = PreviousDepth.Load(int3(clamp(corner + int2(column, row), 0, last), 0));
            bool isHere = row >= 0 && row <= 1 && column >= 0 && column <= 1;
            least = isHere ? min(least, was) : least;
            most = isHere ? max(most, was) : most;
            mostBeside = max(mostBeside, was);
        }
    }

    float nearer = depth * (1.0f + SameWithin);
    bool isAnother = least > nearer || (isMoved && most < depth * (1.0f - SameWithin));
    return float2(isAnother ? 1.0f : 0.0f, mostBeside > nearer ? 1.0f : 0.0f);
}

// The pictures hold dimmed light.
[shader("fragment")]
float4 Gather_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    Texture2D light = pictures[NonUniformResourceIndex(SceneLight)];
    uint2 whole;
    light.GetDimensions(whole.x, whole.y);
    float2 size = float2(whole);
    int2 last = int2(whole) - 1;
    int2 pixel = int2(input.position.xy);
    // Where in the pixel the frame's sample is, from its middle.
    float2 sampled = -ClipShift * 0.5f * size;

    float4 mean = 0.0f;
    float4 squares = 0.0f;
    float4 least = 1e9f;
    float4 most = -1e9f;
    float4 now = 0.0f;
    float weights = 0.0f;
    float nearest = -1.0f;
    float farthestDepth = 1e9f;
    int2 nearestPixel = pixel;
    for (int row = -1; row <= 1; row++)
    {
        for (int column = -1; column <= 1; column++)
        {
            int2 at = clamp(pixel + int2(column, row), 0, last);
            float4 color = Apart(Dimmed(light.Load(int3(at, 0))));
            mean += color;
            squares += color * color;
            least = min(least, color);
            most = max(most, color);
            float2 away = float2(column, row) + sampled;
            float weight = exp(-2.3f * dot(away, away));
            now += color * weight;
            weights += weight;
            // An edge moves as the nearer of what is on its two sides.
            float depth = SceneDepth.Load(int3(at, 0));
            farthestDepth = min(farthestDepth, depth);
            if (depth > nearest)
            {
                nearest = depth;
                nearestPixel = at;
            }
        }
    }

    now /= weights;
    if (HasHistory == 0u)
    {
        return max(Together(now), 0.0f);
    }

    float2 motion = 0.0f;
    float depthBefore = 0.0f;
    if (HasOwnMotion != 0u)
    {
        float3 own = pictures[NonUniformResourceIndex(OwnMotion)].Load(int3(nearestPixel, 0)).xyz;
        motion = own.xy;
        depthBefore = own.z;
    }

    bool isMoved = any(motion != 0.0f);
    if (!isMoved)
    {
        float2 clip = (float2(nearestPixel) + 0.5f) / size * 2.0f - 1.0f - ClipShift;
        float4 before = mul(float4(clip, nearest, 1.0f), PreviousFromClip);
        motion = before.w > 0.0f ? (before.xy / before.w - clip) * 0.5f : 2.0f;
        depthBefore = before.z / max(before.w, 1e-9f);
    }

    float2 uv = input.position.xy / size + motion;
    if (any(uv < 0.0f) || any(uv > 1.0f))
    {
        return max(Together(now), 0.0f);
    }

    float moved = saturate(length(motion * size) * 2.0f);
    float2 another = AnotherBefore((float2(nearestPixel) + 0.5f) / size + motion, size, depthBefore, isMoved);
    mean /= 9.0f;
    float4 spread = sqrt(max(squares / 9.0f - mean * mean, 0.0f)) * lerp(HeldWithin, MovedHeldWithin, moved);
    float4 low = max(least, mean - spread);
    float4 high = min(most, mean + spread);
    float4 history = Apart(HistoryAt(uv, size));
    // Toward the middle of the box, not each number to its own side: the color stays of one hue. The opacity is held by
    // itself: where all is opaque, its box has no thickness.
    float3 middle = (low.xyz + high.xyz) * 0.5f;
    float3 thickness = max((high.xyz - low.xyz) * 0.5f, ThinnestBox);
    float3 off = history.xyz - middle;
    float3 outside = abs(off / thickness);
    float farthest = max(outside.x, max(outside.y, outside.z));
    history.xyz = farthest > 1.0f ? middle + off / farthest : history.xyz;
    history.w = clamp(history.w, low.w, high.w);

    // Another surface's color would show through this one for as long as it takes to fade; so would the edge of one
    // that moved off, on a surface that has no edge here now.
    bool isEven = farthestDepth > nearest * (1.0f - SameWithin);
    float share = another.x > 0.0f || (another.y > 0.0f && isEven && moved > 0.0f)
        ? 1.0f
        : max(lerp(LeastShare, MovedShare, moved), 1.0f / (GatheredFrames + 1.0f));
    return max(Together(lerp(history, now, share)), 0.0f);
}

// The picture gathered as light again, a little sharper: the frames averaged blur it.
[shader("fragment")]
float4 Sharpen_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    Texture2D gathered = pictures[NonUniformResourceIndex(History)];
    uint2 whole;
    gathered.GetDimensions(whole.x, whole.y);
    int2 last = int2(whole) - 1;
    int2 pixel = int2(input.position.xy);
    float4 here = gathered.Load(int3(pixel, 0));
    float4 left = gathered.Load(int3(max(pixel - int2(1, 0), 0), 0));
    float4 right = gathered.Load(int3(min(pixel + int2(1, 0), last), 0));
    float4 up = gathered.Load(int3(max(pixel - int2(0, 1), 0), 0));
    float4 down = gathered.Load(int3(min(pixel + int2(0, 1), last), 0));
    float4 sharp = here + (here - (left + right + up + down) * 0.25f) * SharpenedBy;
    float4 low = min(here, min(min(left, right), min(up, down)));
    float4 high = max(here, max(max(left, right), max(up, down)));
    return Undimmed(clamp(sharp, low, high));
}

struct GIVEN_DEPTH
{
    float4 color : SV_TARGET;
    float depth : SV_DEPTH;
};

// The depth of the scene for the frame it is laid over: what is drawn after is hidden by it.
[shader("fragment")]
GIVEN_DEPTH Depth_PS(FULLSCREEN_PIXEL input)
{
    GIVEN_DEPTH output;
    output.color = 0.0f;
    output.depth = SceneDepth.Load(int3(int2(input.position.xy), 0));
    return output;
}

technique Smoothing
{
    pass Gather
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Gather_PS;
    }

    pass Sharpen
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Sharpen_PS;
    }

    pass Depth
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Depth_PS;
    }
}
