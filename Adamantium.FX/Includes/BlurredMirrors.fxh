// What rough surfaces mirror: a mean of what the rays of one of each four pixels met round it, by how much of the light
// from there it sends to the eye (Stachowiak, "Stochastic Screen-Space Reflections", 2015). In view space.

// Up to that roughness a mirror is as sharp as one ray a pixel, all of them where that is 1, and from this one on it is
// blurred alone.
float SharpMirror;
static const float BlurredMirror = 0.16f;

// By what share of its depth a surface may be off and still be the same.
static const float SameDepth = 0.002f;
// The cosine between two mirrored ways from which on what is seen there is not evened out together.
static const float SameWay = 0.8f;
// The same for what single rays met: of bumps that lean apart one's light is not the other's.
static const float SameRay = 0.995f;

// The golden angle, by which each tap is turned from the last.
static const float TapTurn = 2.39996323f;

// What a pixel of the quarter mirrors, as those round it take it.
struct MirroredPixel
{
    // As EvenDepth tells it.
    float depth;
    // Where the mirrored ray goes.
    uint way;
    // Of what the ray met, without the environment: that is known without a ray.
    uint light;
    // How much of the environment what was met hides, which of its four pixels it is, and how many times as far off as
    // the pixel is wide what was met is.
    uint coverCornerAway;
};

// The surface of such a pixel, as the pixel itself takes it.
struct MirrorSurface
{
    // The way out of its triangle, whatever its normal map says.
    uint outward;
    // The roughness, from 0 to 65535, and in the high half which of the four pixels it is.
    uint roughAndCorner;
};

// A rough surface found for a pixel, for the one of each four that is to send its ray.
struct FoundMirror
{
    float depth;
    float3 position;
    uint outward;
    uint way;
    float rough;
    // How far it faces the eye: the cosine between.
    float facing;
};

groupshared FoundMirror foundMirrors[64];

MirroredPixel* MirroredPixels;
MirrorSurface* MirrorSurfaces;
// The light blurred and, in the low half beside it, its cover; in the high half how many pixels far it was taken from.
// At last the light alone, with the environment.
uint2* SpreadMirrors;
uint2* EvenedMirrors;
// What the rays met, as the light and its cover, in the mean of four by four pixels of the quarter, and of sixteen by
// sixteen.
uint2* NearMeans;
uint2* WideMeans;
// How many pixels the quarter has across and down.
uint2 MirrorsSize;

uint PlaceInGroup(uint2 pixel)
{
    return (pixel.y & 7) * 8 + (pixel.x & 7);
}

// Which of the four pixels of one of the quarter it is, across and down.
uint2 CornerOf(uint corner)
{
    return uint2(corner & 1, corner >> 1);
}

uint CoverCornerAway(float cover, uint corner, float away)
{
    return (uint)(saturate(cover) * 16383.0f + 0.5f) | corner << 14 | f32tof16(min(away, 65000.0f)) << 16;
}

// Without half floats: lights cast shadows on graphics cards that have none too.
uint RoughAndCorner(float rough, uint corner)
{
    return (uint)(saturate(rough) * 65535.0f + 0.5f) | corner << 16;
}

float RoughOf(MirrorSurface surface)
{
    return (surface.roughAndCorner & 0xFFFF) / 65535.0f;
}

float CoverOf(MirroredPixel there)
{
    return (there.coverCornerAway & 0x3FFF) / 16383.0f;
}

// How far what the ray met moves in the mirror from a pixel to the next, as an angle.
float MovedOf(MirroredPixel there, float pixelAcross)
{
    float itsAcross = 2.0f * PixelAcross(DepthFromEven(there.depth));
    return pixelAcross / max(f16tof32(there.coverCornerAway >> 16) * itsAcross, 1e-3f);
}

// Notes a surface found for a pixel.
void NoteMirror(uint2 pixel, float depth, float3 position, float3 outward, float3 way, float rough, float facing)
{
    FoundMirror mirror;
    mirror.depth = depth;
    mirror.position = position;
    mirror.outward = PackedWay(mul(float4(outward, 0.0f), view).xyz);
    mirror.way = PackedWay(mul(float4(way, 0.0f), view).xyz);
    mirror.rough = rough;
    mirror.facing = facing;
    foundMirrors[PlaceInGroup(pixel)] = mirror;
}

void NoteNoMirror(uint2 pixel)
{
    foundMirrors[PlaceInGroup(pixel)].depth = NoSurface;
}

// Keeps one of each four for its ray: as on a chessboard the nearest and the farthest by turns, of those as near one
// that faces the eye more. So a bar a pixel wide survives wherever it is, and so does what is behind a grille of them.
void KeepMirror(uint2 pixel)
{
    if (any((pixel & 1) != 0) || any(pixel / 2 >= MirrorsSize))
    {
        return;
    }

    float order = ((pixel.x ^ pixel.y) & 2) == 0 ? 1.0f : -1.0f;
    uint picked = 0;
    float depth = NoSurface;
    float facing = 0.0f;
    for (uint i = 0; i < 4; i++)
    {
        FoundMirror there = foundMirrors[PlaceInGroup(pixel + CornerOf(i))];
        if (there.depth == NoSurface)
        {
            continue;
        }

        float its = DepthFromEven(there.depth);
        float same = 0.01f * abs(its);
        if (depth == NoSurface || order * (depth - its) > same ||
            (abs(depth - its) <= same && there.facing > facing + 0.2f))
        {
            picked = i;
            depth = its;
            facing = there.facing;
        }
    }

    uint place = pixel.y / 2 * MirrorsSize.x + pixel.x / 2;
    FoundMirror mirror = foundMirrors[PlaceInGroup(pixel + CornerOf(picked))];
    MirroredPixel own;
    own.depth = mirror.depth;
    own.way = mirror.way;
    // Where the ray starts, until it is sent: to the last bit, or it would meet the surface itself.
    own.light = asuint(mirror.position.x);
    own.coverCornerAway = asuint(mirror.position.y);
    SpreadMirrors[place].x = asuint(mirror.position.z);
    MirroredPixels[place] = own;
    MirrorSurfaces[place].outward = mirror.outward;
    MirrorSurfaces[place].roughAndCorner = RoughAndCorner(mirror.rough, picked);
}

bool IsInMirrors(int2 pixel)
{
    return all(pixel >= 0) && all(pixel < int2(MirrorsSize));
}

// The middle, on the view, of the pixel whose surface one of the quarter has.
float2 MiddleOf(int2 pixel, MirroredPixel there)
{
    return float2(pixel * 2 + int2(CornerOf(there.coverCornerAway >> 14 & 3))) + 0.5f;
}

float3 PlaceOf(int2 pixel, MirroredPixel there)
{
    float depth = DepthFromEven(there.depth);
    float2 clip = (MiddleOf(pixel, there) / ViewportRect.zw * 2.0f - 1.0f) * InverseScale;
    return float3(clip * (depth * ClusterW.x + ClusterW.y), depth);
}

// Whether a place that far aside is on the same surface, bent a little or not.
bool IsAlong(float3 aside, float3 outward, float pixelAcross)
{
    return abs(dot(aside, outward)) <= 0.35f * length(aside) + pixelAcross;
}

// A number from 0 to 1 for each pixel of four by four, those beside each other far from each other.
float TurnOf(uint2 pixel)
{
    uint2 bits = uint2(pixel.x ^ pixel.y, pixel.y);
    return ((bits.x & 1) * 8 + (bits.y & 1) * 4 + (bits.x & 2) + (bits.y >> 1 & 1) + 0.5f) / 16.0f;
}

// How much of the light a place at a cosine gives comes past the bumps before it (Smith), a: the roughness squared.
float PastBumps(float cosine, float a)
{
    float squared = a * a;
    return 2.0f * cosine / (cosine + sqrt(squared + (1.0f - squared) * cosine * cosine));
}

// Sends the mirrored rays of the quarter. Not where the surfaces are found: there three pixels of four would wait for
// the fourth.
[shader("compute")]
[numthreads(8, 8, 1)]
void SendMirroredRays_CS(uint3 id : SV_DispatchThreadID)
{
    uint place = id.y * MirrorsSize.x + id.x;
    if (any(id.xy >= MirrorsSize) || MirroredPixels[place].depth == NoSurface)
    {
        return;
    }

    MirroredPixel own = MirroredPixels[place];
    float3 position = asfloat(uint3(own.light, own.coverCornerAway, SpreadMirrors[place].x));
    float3 way = normalize(mul(float4(UnpackedWay(own.way), 0.0f), WorldFromView).xyz);
    float3 inView = mul(float4(position, 1.0f), view).xyz;
    MirrorSurface surface = MirrorSurfaces[place];
    float cover;
    float away;
    float3 light = LightMet(position, way, inView, RoughOf(surface), cover, away);
    MirroredPixels[place].light = Packed(light);
    MirroredPixels[place].coverCornerAway = CoverCornerAway(cover, surface.roughAndCorner >> 16,
        away / (2.0f * PixelAcross(inView.z)));
}

// The mean of what is given for four by four pixels of the quarter that far apart, those of the same surface.
uint2 MeanRound(int2 pixel, int apart, uint2* given)
{
    MirroredPixel own = MirroredPixels[pixel.y * MirrorsSize.x + pixel.x];
    float3 position = PlaceOf(pixel, own);
    float3 outward = UnpackedWay(MirrorSurfaces[pixel.y * MirrorsSize.x + pixel.x].outward);
    float3 way = UnpackedWay(own.way);
    float pixelAcross = 2.0f * PixelAcross(position.z);
    float3 light = 0.0f;
    float cover = 0.0f;
    float sum = 0.0f;
    // The next mean leans to the other side.
    int first = apart == 1 ? -2 : -1;
    for (int i = 0; i < 16; i++)
    {
        int2 beside = pixel + (int2(i % 4, i / 4) + first) * apart;
        if (!IsInMirrors(beside))
        {
            continue;
        }

        uint at = beside.y * MirrorsSize.x + beside.x;
        MirroredPixel there = MirroredPixels[at];
        if (there.depth == NoSurface || dot(UnpackedWay(there.way), way) < SameRay ||
            !IsAlong(PlaceOf(beside, there) - position, outward, pixelAcross))
        {
            continue;
        }

        light += apart == 1 ? Unpacked(there.light) : Unpacked(given[at].x);
        cover += apart == 1 ? CoverOf(there) : f16tof32(given[at].y);
        sum += 1.0f;
    }

    // The pixel itself is always one of them.
    return uint2(Packed(light / sum), f32tof16(cover / sum));
}

[shader("compute")]
[numthreads(8, 8, 1)]
void MeanNear_CS(uint3 id : SV_DispatchThreadID)
{
    uint place = id.y * MirrorsSize.x + id.x;
    if (all(id.xy < MirrorsSize) && MirroredPixels[place].depth != NoSurface)
    {
        NearMeans[place] = MeanRound(int2(id.xy), 1, NearMeans);
    }
}

[shader("compute")]
[numthreads(8, 8, 1)]
void MeanWide_CS(uint3 id : SV_DispatchThreadID)
{
    uint place = id.y * MirrorsSize.x + id.x;
    if (all(id.xy < MirrorsSize) && MirroredPixels[place].depth != NoSurface)
    {
        WideMeans[place] = MeanRound(int2(id.xy), 4, NearMeans);
    }
}

// The mean of what the rays met round a pixel of the quarter, over about that many pixels across.
float3 LightRound(int2 pixel, MirroredPixel there, float across, out float cover)
{
    uint place = pixel.y * MirrorsSize.x + pixel.x;
    uint2 near = NearMeans[place];
    float level = clamp(0.5f * log2(max(across, 1.0f)), 0.0f, 2.0f);
    if (level < 1.0f)
    {
        cover = lerp(CoverOf(there), f16tof32(near.y), level);
        return lerp(Unpacked(there.light), Unpacked(near.x), level);
    }

    uint2 wide = WideMeans[place];
    cover = lerp(f16tof32(near.y), f16tof32(wide.y), level - 1.0f);
    return lerp(Unpacked(near.x), Unpacked(wide.x), level - 1.0f);
}

// Takes for each pixel of the quarter what the rays round it met, as far off as its roughness reaches there.
[shader("compute")]
[numthreads(8, 8, 1)]
void SpreadMirrors_CS(uint3 id : SV_DispatchThreadID)
{
    uint place = id.y * MirrorsSize.x + id.x;
    if (any(id.xy >= MirrorsSize) || MirroredPixels[place].depth == NoSurface)
    {
        return;
    }

    MirroredPixel own = MirroredPixels[place];
    MirrorSurface surface = MirrorSurfaces[place];
    int2 pixel = int2(id.xy);
    float3 position = PlaceOf(pixel, own);
    float3 outward = UnpackedWay(surface.outward);
    float3 way = UnpackedWay(own.way);
    float3 toEye = ToEyeFrom(position);
    float3 n = normalize(way + toEye);
    float rough = RoughOf(surface);
    float a = max(rough * rough, 1e-3f);
    float pixelAcross = 2.0f * PixelAcross(position.z);
    float ownCover = CoverOf(own);

    // How much the mirrored way turns from a pixel to the next: a ball's turns fast, and few pixels round are enough.
    float turned = 1.0f;
    for (int i = 0; i < 4; i++)
    {
        int2 beside = pixel + (i < 2 ? int2(i * 2 - 1, 0) : int2(0, i * 2 - 5));
        if (IsInMirrors(beside))
        {
            MirroredPixel there = MirroredPixels[beside.y * MirrorsSize.x + beside.x];
            float pixels = 0.5f * distance(MiddleOf(beside, there), MiddleOf(pixel, own));
            turned = there.depth == NoSurface ? turned : min(turned, length(UnpackedWay(there.way) - way) / pixels);
        }
    }

    // What is near moves by the pixel's own width too.
    float moved = ownCover * MovedOf(own, pixelAcross);
    // Taken from nearer, the lobe would lack too much of its light, and what is in reach would shine for the rest.
    float wide = 2.0f * atan(4.0f * a);
    float farthest = 0.5f * MirrorsSize.y;
    float turn = TurnOf(id.xy);
    // So does what is near and seen beside it in the mirror, the less the farther aside.
    const uint Looks = 8;
    for (uint i = 0; i < Looks; i++)
    {
        float far = farthest * exp2(-0.75f * (i + turn));
        float around = TapTurn * i + 2.0f * Pi * frac(turn * 3.77f);
        int2 beside = pixel + int2(round(far * float2(cos(around), sin(around))));
        if (IsInMirrors(beside))
        {
            MirroredPixel there = MirroredPixels[beside.y * MirrorsSize.x + beside.x];
            bool isAlong = there.depth != NoSurface &&
                IsAlong(PlaceOf(beside, there) - position, outward, pixelAcross);
            float theirs = isAlong ? CoverOf(there) * MovedOf(there, pixelAcross) : 0.0f;
            moved = max(moved, theirs * saturate(1.0f - far * theirs / wide));
        }
    }

    float reach = min(wide / max(turned + moved, 1e-6f), farthest);
    // Rays that met nothing go as if to a sky as far off as what is near, or no farther than for the taps to reach all
    // of it that the surface shows: what is round a thing in the mirror counts as much as the thing.
    float movedSky = max(moved, wide / farthest - turned);

    const uint Taps = 16;
    float3 light = 0.0f;
    float cover = 0.0f;
    float sum = 0.0f;
    for (uint i = 0; i < Taps; i++)
    {
        // The first is the pixel's own, or a thin thing might find none of its rays; the others closer together in the
        // middle, where the lobe gives the most.
        float even = i == 0 ? 0.0f : (i + frac(turn * 7.31f)) / Taps;
        float far = even * sqrt(even);
        float around = TapTurn * i + 2.0f * Pi * turn;
        int2 beside = pixel + int2(round(reach * far * float2(cos(around), sin(around))));
        if (!IsInMirrors(beside))
        {
            continue;
        }

        MirroredPixel there = MirroredPixels[beside.y * MirrorsSize.x + beside.x];
        if (there.depth == NoSurface)
        {
            continue;
        }

        float3 aside = PlaceOf(beside, there) - position;
        if (!IsAlong(aside, outward, pixelAcross))
        {
            continue;
        }

        // Seen from here, not from there, what the ray met is another way, and as big as it is far.
        float theirCover = CoverOf(there);
        float theirMoved = lerp(movedSky, MovedOf(there, pixelAcross), theirCover);
        float3 toMet = UnpackedWay(there.way) + aside * (theirMoved / pixelAcross);
        float longer = max(length(toMet), 1e-4f);
        toMet /= longer;
        float size = (theirMoved + turned) / longer;

        float cosine = dot(n, toMet);
        if (cosine <= 0.0f)
        {
            continue;
        }

        // The GGX distribution, and the taps, thinner the farther from the middle, weighed even.
        float bent = dot(n, normalize(toMet + toEye));
        float spread = bent * bent * (a * a - 1.0f) + 1.0f;
        float weight = a * a / (spread * spread) * PastBumps(cosine, a) * size * size * max(even * even, 0.02f);
        // The farther from the middle, the farther the taps are apart, and what is between them, such as a small lamp,
        // is not to be missed.
        float coverRound;
        light += weight * LightRound(beside, there, 0.27f * reach * even, coverRound);
        cover += weight * coverRound;
        sum += weight;
    }

    bool isAny = sum > 0.0f;
    SpreadMirrors[place] = uint2(isAny ? Packed(light / sum) : own.light,
        f32tof16(isAny ? cover / sum : ownCover) | f32tof16(reach) << 16);
}

// Evens out what so few taps leave uneven where they are taken from far, by a mean of an eighth as far.
[shader("compute")]
[numthreads(8, 8, 1)]
void EvenMirrors_CS(uint3 id : SV_DispatchThreadID)
{
    uint place = id.y * MirrorsSize.x + id.x;
    if (any(id.xy >= MirrorsSize) || MirroredPixels[place].depth == NoSurface)
    {
        return;
    }

    uint2 own = SpreadMirrors[place];
    int2 pixel = int2(id.xy);
    float3 position = PlaceOf(pixel, MirroredPixels[place]);
    float3 outward = UnpackedWay(MirrorSurfaces[place].outward);
    float3 way = UnpackedWay(MirroredPixels[place].way);
    float pixelAcross = 2.0f * PixelAcross(position.z);
    float reach = f16tof32(own.y >> 16);

    const uint Taps = 12;
    float turn = TurnOf(id.xy);
    float3 light = 0.0f;
    float cover = 0.0f;
    float sum = 0.0f;
    for (uint i = 0; i < Taps; i++)
    {
        float far = i == 0 ? 0.0f : sqrt((i + frac(turn * 5.17f)) / Taps);
        float around = TapTurn * i + 2.0f * Pi * turn;
        int2 beside = pixel + int2(round(0.12f * reach * far * float2(cos(around), sin(around))));
        if (!IsInMirrors(beside))
        {
            continue;
        }

        uint at = beside.y * MirrorsSize.x + beside.x;
        MirroredPixel mirrored = MirroredPixels[at];
        if (mirrored.depth == NoSurface || dot(UnpackedWay(mirrored.way), way) < SameWay ||
            !IsAlong(PlaceOf(beside, mirrored) - position, outward, pixelAcross))
        {
            continue;
        }

        // A sharp one among the blurred, or the other way round, is not of the same blur.
        uint2 there = SpreadMirrors[at];
        float theirReach = f16tof32(there.y >> 16);
        float alike = (min(theirReach, reach) + 1.0f) / (max(theirReach, reach) + 1.0f);
        float weight = alike * alike * exp(-2.0f * far * far);
        light += weight * Unpacked(there.x);
        cover += weight * f16tof32(there.y & 0xFFFF);
        sum += weight;
    }

    bool isAny = sum > 0.0f;
    EvenedMirrors[place] = uint2(isAny ? Packed(light / sum) : own.x,
        f32tof16(isAny ? cover / sum : f16tof32(own.y & 0xFFFF)) | f32tof16(reach) << 16);
}

// Takes out the pattern of four by four the taps are turned by, with a mean over it, and adds the environment.
[shader("compute")]
[numthreads(8, 8, 1)]
void SmoothMirrors_CS(uint3 id : SV_DispatchThreadID)
{
    uint place = id.y * MirrorsSize.x + id.x;
    if (any(id.xy >= MirrorsSize) || MirroredPixels[place].depth == NoSurface)
    {
        return;
    }

    int2 pixel = int2(id.xy);
    MirrorSurface surface = MirrorSurfaces[place];
    float3 position = PlaceOf(pixel, MirroredPixels[place]);
    float3 outward = UnpackedWay(surface.outward);
    float3 way = UnpackedWay(MirroredPixels[place].way);
    float pixelAcross = 2.0f * PixelAcross(position.z);
    // What was taken from near is sharp, and is to stay so.
    float wide = clamp(0.5f * f16tof32(EvenedMirrors[place].y >> 16), 0.25f, 3.0f);
    float3 light = 0.0f;
    float cover = 0.0f;
    float sum = 0.0f;
    for (int i = 0; i < 16; i++)
    {
        int2 aside = int2(i % 4, i / 4) - 2;
        int2 beside = pixel + aside;
        if (!IsInMirrors(beside))
        {
            continue;
        }

        uint at = beside.y * MirrorsSize.x + beside.x;
        MirroredPixel there = MirroredPixels[at];
        if (there.depth == NoSurface || dot(UnpackedWay(there.way), way) < SameWay ||
            !IsAlong(PlaceOf(beside, there) - position, outward, pixelAcross))
        {
            continue;
        }

        uint2 evened = EvenedMirrors[at];
        float weight = exp(-dot(float2(aside), float2(aside)) / (2.0f * wide * wide));
        light += weight * Unpacked(evened.x);
        cover += weight * f16tof32(evened.y & 0xFFFF);
        sum += weight;
    }

    // The pixel itself is always one of them.
    float rough = RoughOf(surface);
    SpreadMirrors[place].x = Packed(light / sum + (1.0f - cover / sum) * EnvironmentSpecular(way, position, rough));
}

// What a surface mirrors, blurred: a mean of those of the four pixels of the quarter round it that see the same one, or
// otherwise where none does. depth and slope: the surface's, as EvenDepth tells it and as that changes across pixels.
float3 BlurredAt(float2 pixel, float depth, float2 slope, float3 way, float3 otherwise)
{
    int2 corner = int2(floor((pixel - 1.0f) * 0.5f));
    // In a flat view a depth may be 0, and no share of it is anything.
    float inFlat = ClusterW.x == 0.0f ? 0.1f * PixelAcross(0.0f) : 0.0f;
    float same = SameDepth * abs(depth) + abs(slope.x) + abs(slope.y) + inFlat;
    float3 light = 0.0f;
    float sum = 0.0f;
    for (int i = 0; i < 4; i++)
    {
        int2 beside = corner + int2(CornerOf(i));
        if (!IsInMirrors(beside))
        {
            continue;
        }

        uint at = beside.y * MirrorsSize.x + beside.x;
        MirroredPixel there = MirroredPixels[at];
        float2 toThere = MiddleOf(beside, there) - pixel;
        if (there.depth == NoSurface || abs(there.depth - depth - dot(slope, toThere)) > same)
        {
            continue;
        }

        // Those that mirror another way count for little, but at the rim of a ball there are no others.
        float2 near = saturate(1.0f - 0.5f * abs(toThere));
        float alike = pow(max(dot(UnpackedWay(there.way), way), 0.0f), 16.0f);
        float weight = (near.x * near.y + 1e-3f) * (alike + 1e-6f);
        light += weight * Unpacked(SpreadMirrors[at].x);
        sum += weight;
    }

    return sum > 0.0f ? light / sum : otherwise;
}
