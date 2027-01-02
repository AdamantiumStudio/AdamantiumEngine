// A scene drawn with one sample a pixel, in another place of the pixel each frame, smoothed by the frames before it:
// each pixel is looked up where it was in the last picture, whose color there is held to what the frame has round the
// pixel, and a little of the frame is added (Karis, "High Quality Temporal Supersampling", 2014). The picture may have
// more pixels than the frame: each takes the more of a frame, the nearer to it one of the frame's samples is.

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
// How far what moved by itself went in the frame before.
uint PreviousOwnMotion;
uint HadOwnMotion;
// What Trace found for each pixel of the frame.
uint Traces;
uint History;
uint HasHistory;
// How many frames the picture before was gathered from, as far as they are counted.
uint GatheredFrames;
// From where a point is in the frame, its shift taken off, to where it was in the last one, in clip space.
float4x4 PreviousFromClip;
// The same for the sky, which has no depth: it does not go along with the ground a planet has under the view.
float4x4 PreviousSkyFromClip;
// How far the frame is shifted, in clip space.
float2 ClipShift;
// How many pixels the picture has.
float2 PictureSize;
// How many times brighter than it is the light is shown.
float Brightness;

static const float Pi = 3.14159265f;

// The least of the frame a pixel takes, where nothing about it changed.
static const float LeastShare = 0.035f;
// The same where the picture moves across the pixels: looked up between them it blurs with every frame.
static const float MovedShare = 0.14f;
// The same where another surface was: the last picture's color, held to those round the pixel, is little else. Not all
// of it: the samples of a frame meet a blade of grass and those of the next one miss it, and it would flash.
static const float AnotherShare = 0.4f;
// How far from the mean of the pixels round it a color may be, in their deviations: where the picture stands, what a
// frame's one sample misses must not be taken for gone.
static const float HeldWithin = 3.0f;
static const float MovedHeldWithin = 1.25f;
// How much of its way back into the box a color outside it goes in a frame, where the picture stands. Edges thinner
// than a pixel are met by the samples of many pixels side by side in one frame and of none in the next: taken for a
// change at once, they flash all over the surface.
static const float HeldBack = 0.1f;
// How many times as far as the edge of the box a color is for nothing of it to be held: from, to.
static const float2 OutOfLight = float2(1.0f, 1.5f);
// How far round a pixel it is looked whether all changed there, in pixels: wider than the patches such edges make. And
// which share of the pixel's own change that must be for the light to have changed, not the samples: from, to.
static const float RoundWithin = 14.0f;
static const float2 ChangedRound = float2(0.3f, 0.6f);
// A change of less than this is not looked into.
static const float LeastChange = 0.01f;
// By how many of its likely errors the light round a pixel must have gone up or down for that to be more than the
// samples' doing: from, to. And how much of it is made up for in a frame.
static const float2 SureAt = float2(2.0f, 4.0f);
static const float MadeUp = 0.5f;
// The same where the picture stands. Put right by the pixels round it, as they are by theirs, each sways farther off
// unless the frame holds it, which adds little there: by more, smooth light grows a pattern of dots.
static const float MadeUpStill = 0.05f;
// By which share of itself it may go so in a frame: by more, it is another thing's light.
static const float MostGone = 0.25f;
// Moved by less than this share of a pixel, it stands: worked out by matrices, a still one's motion is not quite
// nought.
static const float StillWithin = 0.02f;
// By which share of its depth a surface is another one.
static const float SameWithin = 0.015f;
// The same some way off on it: it may lie aslant.
static const float RoundSameWithin = 0.2f;
// The thinnest half of the box a color is held to: over what the pictures round by, or rounding alone counts as far
// out. Where the picture moves, by how light it is there: on a dark smooth road the same would be seen as a print.
static const float ThinnestBox = 0.002f;
static const float MovedThinnestBox = 0.004f;
static const float SharpenedBy = 0.5f;
// How fast a sample counts less, by the square of how far it is from a pixel's middle, in pixels.
static const float SampleFades = 2.3f;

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

// How far what is seen at a pixel, at this depth, was from there in the last frame, in shares of the picture; z: how
// deep it was.
float3 MotionAt(int2 pixel, float depth, float2 size)
{
    if (HasOwnMotion != 0u)
    {
        float3 own = pictures[NonUniformResourceIndex(OwnMotion)].Load(int3(pixel, 0)).xyz;
        if (any(own.xy != 0.0f))
        {
            return own;
        }
    }

    float2 clip = (float2(pixel) + 0.5f) / size * 2.0f - 1.0f - ClipShift;
    float4 before = depth > 0.0f
        ? mul(float4(clip, depth, 1.0f), PreviousFromClip)
        : mul(float4(clip, 0.0f, 1.0f), PreviousSkyFromClip);
    return float3(before.w > 0.0f ? (before.xy / before.w - clip) * 0.5f : 2.0f, before.z / max(before.w, 1e-9f));
}

bool IsStill(float2 motion, float2 size)
{
    return length(motion * size) < StillWithin;
}

// Whether something nearer went from a pixel that stands since the last frame. An edge that stands too is only met by
// the samples of one frame and not of the next: it is at most two pixels away then.
bool IsUncovered(int2 pixel, float depth, float2 size)
{
    int2 last = int2(size) - 1;
    float nearer = depth * (1.0f + SameWithin);
    float before = 0.0f;
    for (int row = -1; row <= 1; row++)
    {
        for (int column = -1; column <= 1; column++)
        {
            before = max(before, PreviousDepth.Load(int3(clamp(pixel + int2(column, row), 0, last), 0)));
        }
    }

    if (before <= nearer)
    {
        return false;
    }

    for (int line = -2; line <= 2; line++)
    {
        for (int place = -2; place <= 2; place++)
        {
            int2 at = clamp(pixel + int2(place, line), 0, last);
            float beside = SceneDepth.Load(int3(at, 0));
            if (beside > nearer && IsStill(MotionAt(at, beside, size).xy, size))
            {
                return false;
            }
        }
    }

    return true;
}

// Whether one of the pixels round a place, from so many before it to so many after, shows a thing that moves by itself:
// one marked with at least so much (OwnMotion.fxh). Not leaves and blades: they sway over the same place again and
// again, and would flash.
bool IsThingAt(uint motion, float least, int2 pixel, int before, int after, int2 last)
{
    for (int row = -before; row <= after; row++)
    {
        for (int column = -before; column <= after; column++)
        {
            int2 at = clamp(pixel + int2(column, row), 0, last);
            if (pictures[NonUniformResourceIndex(motion)].Load(int3(at, 0)).w >= least)
            {
                return true;
            }
        }
    }

    return false;
}

// Whether a thing went off a pixel since the last frame. By depth alone it is not told where it nearly touches what is
// behind it, as a tire does a road.
bool IsPassed(int2 pixel, float2 motion, float2 size)
{
    int2 last = int2(size) - 1;
    // One that has just stopped is still there.
    if (HadOwnMotion == 0u || (HasOwnMotion != 0u && IsThingAt(OwnMotion, 0.25f, pixel, 1, 1, last)))
    {
        return false;
    }

    int2 corner = int2(floor(float2(pixel) + motion * size));
    return IsThingAt(PreviousOwnMotion, 0.75f, corner, 1, 2, last);
}

// How surely it is the light that changed at a pixel that stands, by so much, and not only what its sample met: all
// round it changed as much, as when lightning flashes or a shadow goes over. 0 to 1.
float ChangeOfLight(int2 pixel, float changed, Texture2D light, float2 size)
{
    Texture2D history = pictures[NonUniformResourceIndex(History)];
    int2 last = int2(size) - 1;
    float round = 0.0f;
    for (int i = 0; i < 12; i++)
    {
        // Farther and farther by the golden angle: no row of them meets a row of edges.
        float turn = i * 2.39996f;
        int2 at = clamp(pixel + int2(float2(cos(turn), sin(turn)) * RoundWithin * sqrt((i + 1.0f) / 12.0f)), 0, last);
        float before = Apart(history.SampleLevel(edgeSampler, (float2(at) + 0.5f) / size, 0.0f)).x;
        round += Apart(Dimmed(light.Load(int3(at, 0)))).x - before;
    }

    return smoothstep(ChangedRound.x, ChangedRound.y, round / 12.0f / changed);
}

// By which share of itself the light of the last picture is to go up or down to be as bright round a pixel as the
// frame's. A road seen from another side grows darker all over: the frames before would have it lighter than it is, but
// for where a wheel has just gone off it.
float LightGoneBy(int2 pixel, float2 motion, float depth, float wasDepth, float2 size)
{
    Texture2D light = pictures[NonUniformResourceIndex(SceneLight)];
    Texture2D history = pictures[NonUniformResourceIndex(History)];
    int2 last = int2(size) - 1;
    float round = 0.0f;
    float count = 0.0f;
    float gone = 0.0f;
    float squares = 0.0f;
    for (int i = 0; i < 12; i++)
    {
        float turn = i * 2.39996f;
        int2 at = clamp(pixel + int2(float2(cos(turn), sin(turn)) * RoundWithin * sqrt((i + 1.0f) / 12.0f)), 0, last);
        float2 uv = (float2(at) + 0.5f) / size + motion;
        int2 was = clamp(int2(uv * size), 0, last);
        float lit = Apart(Dimmed(light.Load(int3(at, 0)))).x;
        float shown = Apart(history.SampleLevel(edgeSampler, uv, 0.0f)).x;
        // In the light itself: dimmed, the brightest changes least.
        float by = lit * (1.0f - shown) / max(shown * (1.0f - lit), 1e-5f) - 1.0f;
        // Only what is on the same surface, in both frames.
        float isSame = abs(SceneDepth.Load(int3(at, 0)) - depth) < depth * RoundSameWithin
            && abs(PreviousDepth.Load(int3(was, 0)) - wasDepth) < wasDepth * RoundSameWithin
            && all(uv > 0.0f) && all(uv < 1.0f) ? 1.0f : 0.0f;
        round += isSame;
        // No edge that the frame's samples met or missed.
        isSame *= step(abs(by), MostGone);
        count += isSame;
        gone += by * isSame;
        squares += by * by * isSame;
    }

    // Where the picture stands, thin edges can have a frame miss them all at once.
    if (count < max(4.0f, round * (IsStill(motion, size) ? 0.75f : 0.5f)))
    {
        return 0.0f;
    }

    float moved = saturate(length(motion * size) * 2.0f);
    gone /= count;
    float error = sqrt(max(squares / count - gone * gone, 0.0f) / count);
    float sure = smoothstep(SureAt.x, SureAt.y, abs(gone) / max(error, 1e-6f));
    return gone * sure * lerp(MadeUpStill, MadeUp, moved);
}

// Where what a pixel of the frame shows was in the last one. xy: how far off, in shares of the picture; z: how much of
// the frame to take where another surface was there, 0 where none was, less where it moved by itself; w: LightGoneBy.
// Apart from Gather, since the picture may have several pixels to one of these.
[shader("fragment")]
float4 Trace_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    uint2 whole;
    SceneDepth.GetDimensions(whole.x, whole.y);
    float2 size = float2(whole);
    int2 last = int2(whole) - 1;
    int2 pixel = int2(input.position.xy);
    float nearest = -1.0f;
    float farthest = 1e9f;
    int2 nearestPixel = pixel;
    for (int row = -1; row <= 1; row++)
    {
        for (int column = -1; column <= 1; column++)
        {
            // An edge moves as the nearer of what is on its two sides.
            int2 at = clamp(pixel + int2(column, row), 0, last);
            float depth = SceneDepth.Load(int3(at, 0));
            farthest = min(farthest, depth);
            if (depth > nearest)
            {
                nearest = depth;
                nearestPixel = at;
            }
        }
    }

    float3 went = MotionAt(nearestPixel, nearest, size);
    // Of what was not there in the last frame that has nothing to show, whether it stands before what was, or in its
    // place: a surface that came nearer looks by its depth like an edge met by the samples of one frame only. And what
    // changed its look where it stands, as water with waves on it, has the less to show, the more it did.
    float left = HasOwnMotion != 0u ? pictures[NonUniformResourceIndex(OwnMotion)].Load(int3(nearestPixel, 0)).w : 0.0f;
    if (left < 0.0f)
    {
        return float4(went.xy, min(-left, 1.0f), 0.0f);
    }

    // Behind what went past, as a wheel over a road, nothing of it may stay: it would fade for half a second, a trail
    // of it.
    if (IsPassed(pixel, went.xy, size))
    {
        return float4(went.xy, 1.0f, 0.0f);
    }

    // Another surface's color would show through this one for as long as it takes to fade; so would the edge of one
    // that moved off, on a surface that has no edge here now.
    bool isAnother;
    bool isMoved = false;
    if (IsStill(went.xy, size))
    {
        isAnother = IsUncovered(pixel, nearest, size);
    }
    else
    {
        isMoved = HasOwnMotion != 0u
            && any(pictures[NonUniformResourceIndex(OwnMotion)].Load(int3(nearestPixel, 0)).xy != 0.0f);
        float2 another = AnotherBefore((float2(nearestPixel) + 0.5f) / size + went.xy, size, went.z, isMoved);
        bool isEven = farthest > nearest * (1.0f - SameWithin);
        isAnother = another.x > 0.0f || (another.y > 0.0f && isEven);
    }

    return float4(went.xy, isAnother ? AnotherShare : isMoved ? -1.0f : 0.0f,
        isAnother ? 0.0f : LightGoneBy(pixel, went.xy, nearest, went.z, size));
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
    // The picture's pixels in one of the frame's, and where this one's middle is among the frame's.
    float2 finer = PictureSize / size;
    bool isFiner = any(finer > 1.001f);
    float2 place = input.position.xy / finer;
    int2 pixel = min(int2(place), last);
    // Where the frame's sample of that pixel is, from the middle of the picture's.
    float2 sampled = float2(pixel) + 0.5f - place - ClipShift * 0.5f * size;

    float4 mean = 0.0f;
    float4 squares = 0.0f;
    float4 least = 1e9f;
    float4 most = -1e9f;
    float4 now = 0.0f;
    float weights = 0.0f;
    float4 soft = 0.0f;
    float softWeights = 0.0f;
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
            float softWeight = exp(-SampleFades * dot(away, away));
            soft += color * softWeight;
            softWeights += softWeight;
            float weight = exp(-SampleFades * dot(away * finer, away * finer));
            now += color * weight;
            weights += weight;
        }
    }

    soft /= softWeights;
    now /= max(weights, 1e-12f);
    // How much of a sample falls to the pixel in this frame, by what does in most.
    float met = isFiner ? weights * finer.x * finer.y * SampleFades / Pi : 1.0f;
    if (HasHistory == 0u)
    {
        return max(Together(soft), 0.0f);
    }

    float4 trace = pictures[NonUniformResourceIndex(Traces)].Load(int3(pixel, 0));
    float2 motion = trace.xy;
    float2 uv = input.position.xy / PictureSize + motion;
    if (any(uv < 0.0f) || any(uv > 1.0f))
    {
        return max(Together(soft), 0.0f);
    }

    bool isStill = IsStill(motion, size);
    bool isAnother = trace.z > 0.0f;
    // The camera went past it, and nothing else about it moved.
    bool isPassedBy = !isStill && trace.z == 0.0f;
    float moved = isAnother ? 1.0f : isStill ? 0.0f : saturate(length(motion * PictureSize) * 2.0f);
    mean /= 9.0f;
    float4 spread = sqrt(max(squares / 9.0f - mean * mean, 0.0f)) * lerp(HeldWithin, MovedHeldWithin, moved);
    float4 low = max(least, mean - spread);
    float4 high = min(most, mean + spread);
    float4 history = Apart(HistoryAt(uv, PictureSize));
    // As if its light were so many times brighter before it was dimmed: it never goes past the brightest there is.
    history.xyz *= (1.0f + trace.w) / (1.0f + history.x * trace.w);
    // Toward the middle of the box, not each number to its own side: the color stays of one hue. The opacity is held by
    // itself: where all is opaque, its box has no thickness.
    float3 middle = (low.xyz + high.xyz) * 0.5f;
    float3 thickness = max((high.xyz - low.xyz) * 0.5f,
        isPassedBy ? clamp(MovedThinnestBox * mean.x, 1e-5f, ThinnestBox) : ThinnestBox);
    float3 off = history.xyz - middle;
    float3 outside = abs(off / thickness);
    float farthest = max(outside.x, max(outside.y, outside.z));
    float4 held = float4(farthest > 1.0f ? middle + off / farthest : history.xyz, clamp(history.w, low.w, high.w));
    float back = moved;
    float changed = soft.x - history.x;
    if (isStill && !isAnother && farthest > 1.0f && abs(changed) > LeastChange)
    {
        back = ChangeOfLight(pixel, changed, light, size);
    }

    // Far out of the box it is of another light, as where a shadow has just gone off: held to the edge of the box it
    // would leave a faint print there. Not on what moves by itself, as grass in the wind: each blade that the samples
    // miss would flash.
    if (isPassedBy)
    {
        held.xyz = lerp(held.xyz, soft.xyz, smoothstep(OutOfLight.x, OutOfLight.y, farthest) * moved);
    }

    history = lerp(history, held, lerp(HeldBack, 1.0f, back));

    float share = max(lerp(LeastShare, MovedShare, moved), 1.0f / (GatheredFrames + 1.0f));
    share = isAnother ? trace.z : saturate(share * met);
    now = isAnother ? soft : now;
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
    uint2 size;
    SceneDepth.GetDimensions(size.x, size.y);
    output.depth = SceneDepth.Load(int3(int2(input.position.xy / PictureSize * float2(size)), 0));
    return output;
}

technique Smoothing
{
    pass Trace
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Trace_PS;
    }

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
