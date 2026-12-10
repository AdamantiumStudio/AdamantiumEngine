// The PBR lighting model: metalness and roughness, Cook-Torrance with the GGX distribution, Smith-Schlick geometry and
// Schlick's Fresnel, lit by every light and by its environment map - made of the scene's skybox, or white where it has
// none, the ambient light then its color. It works in linear light, the colors it is given decoded from sRGB. A light of
// strength 1 falling square on a white matt surface gives it 1, as the simple model does.

#include "Numbers.fxh"

// What the environment map's light is taken times: the skybox's strength, or the ambient light over a white map.
float3 EnvironmentIntensity;
// From view space to the skybox's turn, for looking the environment up along a normal or a reflection.
float4x4 SkyFromView;
// The light round each direction: what a matt surface facing it gathers.
TextureCube<float4> EnvironmentIrradiance;
// What is mirrored along each direction, by a rougher surface at each smaller level: roughness 0 at the first, 1 at the
// last.
TextureCube<float4> EnvironmentReflection;
SamplerState environmentSampler;

// An environment capture as the view reads it: its box, its cubes and how it gives way (CaptureVolume).
struct CaptureVolume
{
    // From view space to the box's, -1 to 1 across it.
    float4x4 boxFromView;
    // From a direction in the box's space to the one its cubes are read along.
    float4x4 cubeFromBox;
    // xyz: half the box, in meters; w: how far in from its faces it gives way, in meters.
    float4 halfSizeBlend;
    uint reflectionLevels;
    uint3 reserved;
};

// The most captures a view is lit by.
static const uint MaxCaptures = 8;

// The environment captures of the view, the smaller boxes first, and how many.
CaptureVolume* Captures;
uint CaptureCount;
// From view space to the directions the captures' cubes are read along.
float4x4 CubeFromView;
// Each capture's light and reflection cubes, by its place in Captures.
TextureCube<float4> CaptureIrradiance[MaxCaptures];
TextureCube<float4> CaptureReflection[MaxCaptures];

// How much of the environment a capture gives at a place in its box: all of it inside, less across its blend band, none
// outside.
float CaptureShare(CaptureVolume capture, float3 inBox)
{
    float3 inside = (1.0f - abs(inBox)) * capture.halfSizeBlend.xyz;
    float nearest = min(inside.x, min(inside.y, inside.z));
    return saturate(nearest / max(capture.halfSizeBlend.w, 1e-4f));
}

// Where a reflection from a place in the box meets the box's walls, as the direction from its centre the capture's cube
// is read along: what the capture saw there.
float3 CubeDirectionInBox(CaptureVolume capture, float3 inBox, float3 reflection)
{
    float3 along = mul(float4(reflection, 0.0f), capture.boxFromView).xyz;
    float3 safe = select(abs(along) > 1e-6f, along, 1e-6f);
    float3 toWall = (select(safe > 0.0f, 1.0f, -1.0f) - inBox) / safe;
    float t = min(toWall.x, min(toWall.y, toWall.z));
    return mul(float4(inBox + along * t, 0.0f), capture.cubeFromBox).xyz;
}

// What one light gives a PBR surface: Cook-Torrance with the GGX distribution, Smith-Schlick geometry and Schlick's
// Fresnel.
struct CookTorrance : ILightResponse
{
    float3 base;
    float metal;
    float rough;
    float3 n;
    float3 toEye;

    float3 Respond(float3 toLight, float3 radiance)
    {
        float nl = saturate(dot(n, toLight));
        if (nl <= 0.0f)
        {
            return 0.0f;
        }

        float3 h = normalize(toLight + toEye);
        float nh = saturate(dot(n, h));
        float nv = max(dot(n, toEye), 1e-4f);
        float vh = saturate(dot(toEye, h));
        float a = max(rough * rough, 2e-3f);
        float a2 = a * a;
        float d = nh * nh * (a2 - 1.0f) + 1.0f;
        float distribution = a2 / (Pi * d * d);
        float k = (rough + 1.0f) * (rough + 1.0f) / 8.0f;
        float geometry = nv / (nv * (1.0f - k) + k) * (nl / (nl * (1.0f - k) + k));
        float3 f0 = lerp(0.04f, base, metal);
        float3 fresnel = f0 + (1.0f - f0) * pow(1.0f - vh, 5.0f);
        float3 specular = distribution * geometry * fresnel / (4.0f * nv * nl + 1e-4f);
        float3 diffuse = (1.0f - fresnel) * (1.0f - metal) * base / Pi;
        // Scaled by pi so a light of strength 1 on a white wall gives what the simple model gives.
        return (diffuse + specular) * Pi * radiance * nl;
    }
};

// The environment's light a matt surface at a place gathers round its normal, both given in view space: the captures
// whose boxes hold the place, each its share, the skybox the rest.
float3 EnvironmentDiffuse(float3 n, float3 position)
{
    float3 light = 0.0f;
    float rest = 1.0f;
    float3 inCube = mul(float4(n, 0.0f), CubeFromView).xyz;
    // Unrolled, so each capture's cubes are read at an index known when compiled.
    [unroll]
    for (uint i = 0; i < MaxCaptures; i++)
    {
        if (i < CaptureCount && rest > 0.0f)
        {
            CaptureVolume capture = Captures[i];
            float share = CaptureShare(capture, mul(float4(position, 1.0f), capture.boxFromView).xyz) * rest;
            if (share > 0.0f)
            {
                light += CaptureIrradiance[i].SampleLevel(environmentSampler, inCube, 0).rgb * share;
                rest -= share;
            }
        }
    }

    float3 direction = normalize(mul(float4(n, 0.0f), SkyFromView).xyz);
    return light + EnvironmentIrradiance.SampleLevel(environmentSampler, direction, 0).rgb * EnvironmentIntensity * rest;
}

// The environment's light mirrored along a reflection from a place, both given in view space, at a roughness: between
// the two levels of the nearest roughnesses - from the captures whose boxes hold the place, read where the reflection
// meets each box, the skybox giving the rest.
float3 EnvironmentSpecular(float3 reflection, float3 position, float rough)
{
    float3 light = 0.0f;
    float rest = 1.0f;
    // Unrolled, so each capture's cubes are read at an index known when compiled.
    [unroll]
    for (uint i = 0; i < MaxCaptures; i++)
    {
        if (i < CaptureCount && rest > 0.0f)
        {
            CaptureVolume capture = Captures[i];
            float3 inBox = mul(float4(position, 1.0f), capture.boxFromView).xyz;
            float share = CaptureShare(capture, inBox) * rest;
            if (share > 0.0f)
            {
                float level = saturate(rough) * (capture.reflectionLevels - 1.0f);
                light += CaptureReflection[i].SampleLevel(environmentSampler,
                                                          CubeDirectionInBox(capture, inBox, reflection), level).rgb * share;
                rest -= share;
            }
        }
    }

    float width, height, levels;
    EnvironmentReflection.GetDimensions(0, width, height, levels);
    float3 direction = normalize(mul(float4(reflection, 0.0f), SkyFromView).xyz);
    return light + EnvironmentReflection.SampleLevel(environmentSampler, direction, saturate(rough) * (levels - 1.0f)).rgb
           * EnvironmentIntensity * rest;
}

// The share of the light a surface mirrors from all round at a roughness and a view, as fitted by Karis ("Physically
// Based Shading on Mobile", 2014): x times its Fresnel at head-on, plus y.
float2 EnvironmentShare(float rough, float nv)
{
    const float4 c0 = float4(-1.0f, -0.0275f, -0.572f, 0.022f);
    const float4 c1 = float4(1.0f, 0.0425f, 1.04f, -0.04f);
    float4 r = rough * c0 + c1;
    float a004 = min(r.x * r.x, exp2(-9.28f * nv)) * r.x + r.y;
    return float2(-1.04f, 1.04f) * a004 + r.zw;
}

// The environment's light on a surface: what it gathers round its normal, and what it mirrors along its reflection -
// one bounce, and what the rough surface's further bounces give back of what it misses (Fdez-Aguera, "A
// Multiple-Scattering Microfacet Model for Real-Time Image-based Lighting", 2019), so a white surface sends back all it
// gets; the rest of the light is left to the diffuse part. The surface's place is in view space.
float3 EnvironmentLight(CookTorrance surface, float3 position, float occlusion)
{
    float nv = max(dot(surface.n, surface.toEye), 1e-4f);
    float3 f0 = lerp(0.04f, surface.base, surface.metal);
    float2 share = EnvironmentShare(surface.rough, nv);
    float3 once = f0 * share.x + share.y;
    float missed = 1.0f - (share.x + share.y);
    float3 average = f0 + (1.0f - f0) / 21.0f;
    float3 mirrored = once + once * average / (1.0f - missed * average) * missed;
    float3 diffuse = surface.base * (1.0f - surface.metal) * (1.0f - mirrored) * EnvironmentDiffuse(surface.n, position);
    float3 specular = EnvironmentSpecular(reflect(-surface.toEye, surface.n), position, surface.rough) * mirrored;
    return (diffuse + specular) * occlusion;
}

// The normal facing the eye, bent by the normal map when there is one, in the frame of the mesh's tangent - MikkTSpace's,
// as glTF bakes its maps against: the bitangent the normal crossed with the tangent, its way the tangent's w, running
// along v - which counts from the picture's top, so the map's green, pointing up the picture, bends against it. A mesh
// without tangents has its frame found from how the position and the texture coordinates change across the pixel.
float3 NormalAt(LIT_PIXEL input, MeshInstance copy)
{
    float3 toEye = normalize(-input.viewPosition);
    if (copy.maps.y != NoMap && copy.emission.a > 0.5f)
    {
        // A map of the mesh's own normals - a ground's, from its heights - turned as the copy is, then as the view, and
        // blended with the mesh's by how much the map counts.
        float3 own = MapOf(copy.maps.y, input, float4(0.5f, 0.5f, 1.0f, 1.0f)).xyz * 2.0f - 1.0f;
        float3 mapped = mul(copy.Turned(own), (float3x3)view);
        float3 blended = lerp(normalize(input.viewNormal), normalize(mapped), copy.surface.z);
        return FacingNormal(blended, toEye, input.viewPosition);
    }

    float3 n = FacingNormal(input.viewNormal, toEye, input.viewPosition);
    if (copy.maps.y == NoMap)
    {
        return n;
    }

    float3 bent = MapOf(copy.maps.y, input, float4(0.5f, 0.5f, 1.0f, 1.0f)).xyz * 2.0f - 1.0f;
    bent.xy *= copy.surface.z;
    float3 tangent = input.viewTangent.xyz - n * dot(n, input.viewTangent.xyz);
    if (dot(tangent, tangent) > 1e-8f)
    {
        // The bitangent from the side the mesh faces, not the one seen: the back of a two-sided surface keeps its frame.
        tangent = normalize(tangent);
        float3 front = dot(input.viewNormal, n) < 0.0f ? -n : n;
        float3 bitangent = cross(front, tangent) * (input.viewTangent.w < 0.0f ? -1.0f : 1.0f);
        return normalize(tangent * bent.x - bitangent * bent.y + n * bent.z);
    }

    float3 dp1 = ddx(input.viewPosition);
    float3 dp2 = ddy(input.viewPosition);
    float2 duv1 = ddx(input.uv);
    float2 duv2 = ddy(input.uv);
    float3 dp2perp = cross(dp2, n);
    float3 dp1perp = cross(n, dp1);
    float3 t = dp2perp * duv1.x + dp1perp * duv2.x;
    float3 b = dp2perp * duv1.y + dp1perp * duv2.y;
    float scale = rsqrt(max(max(dot(t, t), dot(b, b)), 1e-20f));
    // The screen's y runs down, the other way to the one the frame's sums assume, which turns t and b both over: t
    // runs against u and b against v, so up the picture.
    return normalize(-t * scale * bent.x + b * scale * bent.y + n * bent.z);
}

// What a copy's surface layers make of a pixel: how much they brighten its color and roughen it, and its normal bent.
struct LayeredSurface
{
    float brightness;
    float roughness;
    float3 n;
};

// One layer's tile read from the side a plane faces, at a place in tiles: its bend - x and y of the plane - then its
// roughness and its brightness, 1 where they leave the surface as it is.
// Read no sharper than its least level of mips.
float4 TileOf(uint tile, float2 at, float2 alongX, float2 alongY, float leastLevel)
{
    float4 read;
    if (leastLevel > 0.0f)
    {
        uint width, height;
        meshTextures[NonUniformResourceIndex(tile)].GetDimensions(width, height);
        float level = log2(max(max(length(alongX), length(alongY)) * width, 1e-6f));
        read = meshTextures[NonUniformResourceIndex(tile)].SampleLevel(sampleType, at, max(level, leastLevel));
    }
    else
    {
        read = meshTextures[NonUniformResourceIndex(tile)].SampleGrad(sampleType, at, alongX, alongY);
    }

    return float4(read.rg * 2.0f - 1.0f, read.b * 2.0f, read.a * 2.0f);
}

// How many hexes a tile's width holds (LayerOrigin.HexesPerTile), and how sharply a hex's read gives way to its
// neighbours' (a power of the weights): wider hexes or softer edges show the tile more, narrower ones blur its detail.
static const float HexesPerTile = 2.0f;
static const float HexContrast = 4.0f;

// The scales a tile is read at, each eight times the one before: the finest its own size; the coarsest some eight
// thousand kilometres a tile - patches seen from as far as a planet is.
static const uint LayerScales = 8;
// The scales read in full - bent, roughened, brightened - the finest of them as long as the pixel spans no more than
// this many of its texels; a scale coarser still only patches the ground's brightness.
static const uint BentScales = 3;
static const float ShownTexels = 2.0f;
// How much the patches count against the scales read in full, and how blurred they are: no sharper than this level of
// mips - their blades, pebbles and cracks grown sixty-four times are no ground's.
static const float PatchStrength = 0.35f;
static const float PatchLeastLevel = 4.0f;

// A hex corner's hash, at a scale: its turn and shift.
uint HexHash(int2 corner, uint scale)
{
    uint hash = uint(corner.x) * 0x8DA6B343u ^ uint(corner.y) * 0xD8163841u ^ scale * 0x9E3779B9u;
    hash ^= hash >> 13;
    hash *= 0x5BD1E995u;
    hash ^= hash >> 15;
    return hash;
}

// Where a pixel is on one plane's hexes at a scale: the mesh's origin there - its whole hexes at the finest scale
// divided down exactly, what is left over joining the place within - and the pixel's place from the origin, in tiles.
struct HexPlace
{
    int2 hexes;
    float2 skewed;
};

HexPlace HexPlaceOf(int2 originHexes, float2 originWithin, float2 at, uint scale)
{
    HexPlace place;
    uint shift = 3u * scale;
    place.hexes = originHexes >> shift;
    float2 left = float2(originHexes - (place.hexes << shift)) + originWithin;
    place.skewed = left / float(1u << shift)
                   + mul(float2x2(1.0f, 0.0f, -0.57735027f, 1.15470054f), at * HexesPerTile);
    return place;
}

// A tile read so it never repeats (hex tiling, Mikkelsen 2022): the plane cut into hexes, each reading the tile turned
// and shifted its own way from its corner, the three nearest blended by how near; each read's bend turned back into the
// plane. The hexes are counted from the mesh's origin, so pieces of one parent read the same hexes where they meet.
float4 HexTileOf(uint tile, HexPlace place, uint scale, float2 alongX, float2 alongY, float leastLevel)
{
    // The three corners round the place on the grid of triangles, and how near each.
    float2 cell = floor(place.skewed);
    float2 inCell = place.skewed - cell;
    float rest = 1.0f - inCell.x - inCell.y;
    float upper = step(0.0f, -rest);
    float sign = 2.0f * upper - 1.0f;
    float3 near = float3(-rest * sign, upper - inCell.y * sign, upper - inCell.x * sign);
    int flip = int(upper);
    int2 offsets[3] = { int2(flip, flip), int2(flip, 1 - flip), int2(1 - flip, flip) };
    // A read blurred to patches gives way to its neighbours gently: sharply, the hexes' edges showed through its soft
    // patches as straight lines.
    near = pow(max(near, 0.0f), lerp(HexContrast, 1.0f, saturate(leastLevel / PatchLeastLevel)));
    near /= max(near.x + near.y + near.z, 1e-6f);

    float4 sum = 0.0f;
    [unroll]
    for (int corner = 0; corner < 3; corner++)
    {
        uint hash = HexHash(place.hexes + int2(cell) + offsets[corner], scale);
        float angle = (hash & 0xFFFFu) * (6.28318530718f / 65536.0f);
        float2 shift = float2((hash >> 16) & 0xFFu, hash >> 24) * (1.0f / 256.0f);
        float c = cos(angle);
        float s = sin(angle);
        float2x2 turn = float2x2(c, -s, s, c);
        // The place from the corner, unskewed back into tiles.
        float2 fromCorner = mul(float2x2(1.0f, 0.0f, 0.5f, 0.8660254f), inCell - float2(offsets[corner])) / HexesPerTile;
        float4 read = TileOf(tile, mul(turn, fromCorner) + shift, mul(turn, alongX), mul(turn, alongY), leastLevel);
        read.xy = mul(read.xy, turn);
        sum += read * near[corner];
    }

    return sum;
}

// A tile at a scale read from the sides of the mesh's own space the normal faces, by how squarely: its roughness and
// brightness, and its bend in the mesh's own space. The place and its change across the pixel in the finest scale's
// tiles.
float4 TriplanarTileOf(uint tile, LayerOrigin origin, uint scale, float leastLevel, float3 place, float3 placeX,
                       float3 placeY, float3 sides, out float3 bent)
{
    float size = 1.0f / float(1u << (3u * scale));
    float4 laid = 0.0f;
    bent = 0.0f;
    if (sides.x > 0.0f)
    {
        HexPlace hexes = HexPlaceOf(origin.hexes.xy, origin.within.xy, place.zy * size, scale);
        float4 read = HexTileOf(tile, hexes, scale, placeX.zy * size, placeY.zy * size, leastLevel) * sides.x;
        bent += float3(0.0f, read.y, read.x);
        laid += read;
    }

    if (sides.y > 0.0f)
    {
        HexPlace hexes = HexPlaceOf(origin.hexes.zw, origin.within.zw, place.xz * size, scale);
        float4 read = HexTileOf(tile, hexes, scale, placeX.xz * size, placeY.xz * size, leastLevel) * sides.y;
        bent += float3(read.x, 0.0f, read.y);
        laid += read;
    }

    if (sides.z > 0.0f)
    {
        HexPlace hexes = HexPlaceOf(origin.hexesFacingZ, origin.withinFacingZ, place.xy * size, scale);
        float4 read = HexTileOf(tile, hexes, scale, placeX.xy * size, placeY.xy * size, leastLevel) * sides.z;
        bent += float3(read.x, read.y, 0.0f);
        laid += read;
    }

    return laid;
}

// The copy's surface layers laid over the pixel (SurfaceLayers): each tile read from the sides of the mesh's own space
// the normal faces, by how squarely, and taken by the layer's share where the pixel is - weights, none unless laid. Read
// at the scale whose texels the pixel spans about ShownTexels of, the next coarser one, and the one past that in
// patches, each by how near the pixel's own scale it is, so a scale gives way to the next smoothly with distance and
// the layers never fade out. The bends of the scales read in full added to the normal (the "UDN" blend), less where
// many texels fall on the pixel, which would only sparkle. The normal comes in and goes out in view space; the copy is
// taken as turned, not stretched.
LayeredSurface LayeredAt(LIT_PIXEL input, MeshInstance copy, float3 n, float4 weights, bool laid)
{
    LayeredSurface layered;
    layered.brightness = 1.0f;
    layered.roughness = 1.0f;
    layered.n = n;

    // The tiles are read by the place's change across the pixel before any pixel goes its own way below.
    float3 place = input.layerPosition / max(copy.layerTileSize, 1e-6f);
    float3 placeX = ddx(place);
    float3 placeY = ddy(place);
    if (!laid)
    {
        return layered;
    }

    float3 own = normalize(mul((float3x3)copy.world, mul((float3x3)view, n)));
    // The sides seen at a slant left out, so a pixel reads one or two tiles a layer, seldom three.
    float3 sides = pow(abs(own), 4.0f);
    sides /= sides.x + sides.y + sides.z;
    sides *= step(0.02f, sides);
    sides /= sides.x + sides.y + sides.z;

    // The place's change across the pixel in the finest scale's tiles, across the way that changes it most.
    float across = max(length(placeX), length(placeY));

    float3 bend = 0.0f;
    [unroll]
    for (uint layer = 0; layer < 4; layer++)
    {
        uint tile = copy.layerTiles[layer];
        float share = weights[layer];
        if (tile == NoMap || share < 1.0f / 255.0f)
        {
            continue;
        }

        // The pixel's own scale, between whole ones: where the finest scale's texels on the pixel - eight times fewer
        // a scale - come down to ShownTexels.
        uint width, height;
        meshTextures[NonUniformResourceIndex(tile)].GetDimensions(width, height);
        float texels = across * width;
        float level = clamp(log2(max(texels, 1e-6f) / ShownTexels) / 3.0f, 0.0f, float(LayerScales - 3u));
        uint first = min(uint(level), LayerScales - 3u);
        float past = level - float(first);

        float4 laidAll = 0.0f;
        float strengths = 0.0f;
        float3 bentAll = 0.0f;
        [unroll]
        for (uint nth = 0; nth < 3; nth++)
        {
            uint scale = first + nth;
            // How far coarser than the pixel's own scale it is: the finer leaving as it goes past, the coarser in full
            // down to patches, the coarsest patches coming in.
            float coarser = float(nth) - past;
            float strength = coarser < 0.0f ? 1.0f + coarser
                : coarser < 1.0f ? lerp(1.0f, PatchStrength, coarser)
                : PatchStrength * (2.0f - coarser);
            if (strength <= 0.0f)
            {
                continue;
            }

            float3 bent;
            float4 read = TriplanarTileOf(tile, copy.layerOrigin, scale, PatchLeastLevel * saturate(coarser), place,
                                          placeX, placeY, sides, bent);
            laidAll += strength * read;
            strengths += strength;
            if (scale < BentScales && coarser < 1.0f)
            {
                // Its texels on the pixel: the fewer, the more its bend counts.
                float scaleTexels = texels / float(1u << (3u * scale));
                float bendShare = 1.0f / (1.0f + 0.5f * max(scaleTexels - 1.0f, 0.0f));
                bentAll += bent * bendShare * (1.0f - abs(coarser));
            }
        }

        // Taken over the scales' strengths, so a tile even all over does what it says.
        laidAll /= max(strengths, 1e-6f);
        layered.roughness += share * (laidAll.z - 1.0f);
        layered.brightness += share * (laidAll.w - 1.0f);
        bend += bentAll * share;
    }

    // The bend turned as the normal is, its length kept through the copy's scale; none leaves the normal as it was.
    float3 turned = copy.Turned(bend) / max(length(copy.Turned(own)), 1e-6f);
    layered.n = normalize(n + mul(turned, (float3x3)view));
    return layered;
}

// What a ground's coloring makes of a pixel: its color in linear light and its layers' shares.
struct GroundColored
{
    float3 color;
    float4 shares;
};

// From none at from to all at to, smoothly; a step where to is not past from.
float Eased(float from, float to, float value)
{
    if (!(to > from))
    {
        return value >= from ? 1.0f : 0.0f;
    }

    float share = saturate((value - from) / (to - from));
    return share * share * (3.0f - 2.0f * share);
}

// A ground's color and layers' shares where it stands height metres over its sea's level - nought without a sea - its
// slope's cosine there being upright: grass to earth by height, sand along the sea, rock where steep, snow where it lies
// (Hyperverse's TerrainColoring, pixel by pixel).
GroundColored GroundColoredAt(GroundColoring coloring, float height, float upright)
{
    float reach = coloring.reach.x;
    float share = reach > 0.0f ? clamp((height + coloring.shore.z) / reach, -1.0f, 1.0f) : 0.0f;
    float steepness = 1.0f - saturate(upright);
    float sand = coloring.shore.w > 0.0f ? 1.0f - Eased(coloring.shore.x, coloring.shore.y, height) : 0.0f;
    float snow = Eased(coloring.heights.z, coloring.heights.w, share)
                 * (1.0f - Eased(coloring.steepnesses.z, coloring.steepnesses.w, steepness));
    float earth = Eased(coloring.heights.x, coloring.heights.y, share);
    float rock = Eased(coloring.steepnesses.x, coloring.steepnesses.y, steepness);

    GroundColored colored;
    colored.color = lerp(coloring.grass.rgb, coloring.earth.rgb, earth);
    colored.color = lerp(colored.color, coloring.sand.rgb, sand);
    colored.color = lerp(colored.color, coloring.rock.rgb, rock);
    colored.color = lerp(colored.color, coloring.snow.rgb, snow);
    colored.shares = lerp(float4(1.0f, 0.0f, 0.0f, 0.0f), float4(0.0f, 1.0f, 0.0f, 0.0f), earth);
    colored.shares = lerp(colored.shares, float4(0.0f, 1.0f, 0.0f, 0.0f), sand);
    colored.shares = lerp(colored.shares, float4(0.0f, 0.0f, 1.0f, 0.0f), rock);
    colored.shares = lerp(colored.shares, float4(0.0f, 0.0f, 0.0f, 1.0f), snow);
    return colored;
}

// How many of its broadest bumps a ground's finer relief repeats after, along each axis (the renderer's
// GroundDetailCells): a piece's place in that span is worked out in double, so the relief goes on from piece to piece.
static const int DetailCells = 256;
static const int MostDetailOctaves = 4;

// The turn from each octave of finer relief to the next, three times finer: whole numbers, so every octave repeats over
// the broadest one's span and one place in it serves them all; a third of it turns by sixty degrees, so the octaves'
// grids do not line up.
static const float3x3 DetailTurn = float3x3(2.0f, -2.0f, 1.0f, 1.0f, 2.0f, 2.0f, -2.0f, -1.0f, 2.0f);

// Each octave's grid moved off the others', so no corner of one falls on a corner of the next.
static const float3 DetailShifts[MostDetailOctaves] =
{
    float3(0.0f, 0.0f, 0.0f), float3(0.37f, 0.71f, 0.13f), float3(0.59f, 0.23f, 0.89f), float3(0.11f, 0.83f, 0.47f)
};

// The slopes a corner of the relief's grid can have: towards the twelve edges of a cube, all as steep.
static const float3 DetailSlopes[12] =
{
    float3(1.0f, 1.0f, 0.0f), float3(-1.0f, 1.0f, 0.0f), float3(1.0f, -1.0f, 0.0f), float3(-1.0f, -1.0f, 0.0f),
    float3(1.0f, 0.0f, 1.0f), float3(-1.0f, 0.0f, 1.0f), float3(1.0f, 0.0f, -1.0f), float3(-1.0f, 0.0f, -1.0f),
    float3(0.0f, 1.0f, 1.0f), float3(0.0f, -1.0f, 1.0f), float3(0.0f, 1.0f, -1.0f), float3(0.0f, -1.0f, -1.0f)
};

// A corner's slope, by a hash of where it falls in the span the relief repeats over.
float3 DetailSlopeAt(int3 corner)
{
    uint3 cell = uint3(corner & (DetailCells - 1));
    uint hash = (cell.x * 0x8DA6B343u) ^ (cell.y * 0xD8163841u) ^ (cell.z * 0xCB1AB31Fu);
    hash ^= hash >> 16;
    hash *= 0x7FEB352Du;
    hash ^= hash >> 15;
    hash *= 0x846CA68Bu;
    hash ^= hash >> 16;
    return DetailSlopes[hash % 12u];
}

// How gradient noise rises along each axis at a point of its grid, its corners' slopes eased together across the cell.
float3 DetailRiseAt(float3 at)
{
    float3 cell = floor(at);
    int3 corner = int3(cell);
    float3 inCell = at - cell;
    float3 eased = inCell * inCell * inCell * (inCell * (inCell * 6.0f - 15.0f) + 10.0f);
    float3 easing = 30.0f * inCell * inCell * (inCell * (inCell - 2.0f) + 1.0f);

    float3 rise = 0.0f;
    [unroll]
    for (int i = 0; i < 8; i++)
    {
        float3 side = float3(i & 1, (i >> 1) & 1, (i >> 2) & 1);
        float3 slope = DetailSlopeAt(corner + int3(side));
        float height = dot(slope, inCell - side);
        float3 share = lerp(1.0f - eased, eased, side);
        float3 shareRise = lerp(-easing, easing, side);
        rise += slope * (share.x * share.y * share.z)
                + height * float3(shareRise.x * share.y * share.z, share.x * shareRise.y * share.z,
                                  share.x * share.y * shareRise.z);
    }

    return rise;
}

// How a ground's finer relief bends its normal where the pixel is, in the mesh's own space: each octave three times finer
// and a third as high as the one before - all as steep - its rise taken along the ground, not up it; an octave gone
// where its bumps are finer than two pixels. at: the pixel in the mesh's own space, pixel: how far it reaches there; up:
// the ground's up.
float3 DetailBendAt(GroundColoring coloring, float4 place, float3 at, float pixel, float3 up)
{
    float wavelength = coloring.detail.x;
    int octaves = int(coloring.detail.z);
    if (octaves <= 0 || !(wavelength > 0.0f))
    {
        return 0.0f;
    }

    float3 cells = (at + place.xyz) / wavelength;
    float3x3 turn = float3x3(1.0f, 0.0f, 0.0f, 0.0f, 1.0f, 0.0f, 0.0f, 0.0f, 1.0f);
    float finer = 1.0f;
    float3 rise = 0.0f;
    [unroll]
    for (int octave = 0; octave < MostDetailOctaves; octave++)
    {
        float shown = 1.0f - smoothstep(0.25f, 0.5f, pixel * finer / wavelength);
        if (octave >= octaves || shown <= 0.0f)
        {
            break;
        }

        // Its rise turned back into the mesh's space - the turn's transpose - over how much finer it is: as steep as the
        // broadest.
        rise += shown * mul(DetailRiseAt(mul(turn, cells) + DetailShifts[octave]), turn) / finer;
        turn = mul(DetailTurn, turn);
        finer *= 3.0f;
    }

    rise *= coloring.detail.y / wavelength;
    return dot(rise, up) * up - rise;
}

// A PBR pixel lit, in linear light, its alpha with it.
float4 LitPBR(LIT_PIXEL input, float4 base)
{
    MeshInstance copy = Instances[input.instance];
    float4 metalRough = MapOf(copy.maps.x, input, float4(1.0f, 1.0f, 1.0f, 1.0f));
    float occlusion = lerp(1.0f, MapOf(copy.maps.z, input, float4(1.0f, 1.0f, 1.0f, 1.0f)).r, copy.surface.w);
    float3 n = NormalAt(input, copy);
    // Where the pixel is in the mesh's own space, and how far it reaches there - before any pixel goes its own way.
    float3 at = input.layerPosition;
    float pixel = max(length(ddx(at)), length(ddy(at)));
    float4 weights;
    if (copy.groundColoring != NoMap)
    {
        // A ground colors itself from its height - its normal map's alpha - and its own normal's slope from its up: away
        // from its ball's centre, or the mesh's -Y.
        GroundColoring coloring = GroundColorings[copy.groundColoring];
        float4 ground = MapOf(copy.maps.y, input, float4(0.5f, 0.5f, 1.0f, 0.0f));
        float3 own = normalize(ground.xyz * 2.0f - 1.0f);
        float3 up = copy.groundCenter.w > 0.5f ? normalize(at - copy.groundCenter.xyz) : float3(0.0f, -1.0f, 0.0f);
        GroundColored colored = GroundColoredAt(coloring, ground.w, dot(own, up));
        base.rgb *= colored.color;
        weights = colored.shares;

        // Its finer relief bends the normal it is lit by, turned as the normal is, its length kept through the copy's
        // scale.
        float3 bend = DetailBendAt(coloring, copy.groundDetailPlace, at, pixel, up);
        float3 turned = copy.Turned(bend) / max(length(copy.Turned(up)), 1e-6f);
        n = normalize(n + mul(turned, (float3x3)view));
    }
    else
    {
        weights = MapOf(copy.layerWeights, input, float4(0.0f, 0.0f, 0.0f, 0.0f));
    }

    LayeredSurface layered = LayeredAt(input, copy, n, weights,
                                       copy.groundColoring != NoMap || copy.layerWeights != NoMap);
    CookTorrance surface;
    surface.base = base.rgb * layered.brightness;
    surface.metal = saturate(copy.surface.x * metalRough.b);
    surface.rough = saturate(copy.surface.y * metalRough.g * layered.roughness);
    surface.n = layered.n;
    surface.toEye = normalize(-input.viewPosition);
    float3 lit = EnvironmentLight(surface, input.viewPosition, occlusion)
                 + DirectLight(surface, input.viewPosition, input.position.xy);
    return float4(lit + EmissionOf(input), base.a);
}
