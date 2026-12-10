// A mesh's copies as the lit effects draw them: what each copy is, the vertex shaders that place it, and what a pixel
// reads of its surface. Both lighting models share it.

#include "ColorSpaces.fxh"
#include "Skinning.fxh"

// A map slot or texture index that names no texture.
static const uint NoMap = 0xFFFFFFFFu;

MeshInstance* Instances;
float4x4* Palettes;
GroundColoring* GroundColorings;
uint InstanceBase;

float4x4 view;
float4x4 viewProjection;
SamplerState sampleType;
// The same, but holding to a texture's edge texels: for copies whose maps end where they end.
SamplerState clampedSampleType;
// Every texture of the resource heap - or of the shared texture set - by its slot there: the copies of one draw each name
// their own. A set of its own, which descriptor sets bind apart from the pass's other resources.
[[vk::binding(0, 1)]]
Texture2D meshTextures[];

// Where a mesh's origin falls on the hexes its surface layers are laid by, at their finest scale, on the planes facing X
// (across z and y), Y (across x and z) and Z (across x and y): the whole hexes and the place within them, worked out in
// double (LayerOrigin).
struct LayerOrigin
{
    // x, y: the plane facing X; z, w: the plane facing Y.
    int4 hexes;
    float4 within;
    int2 hexesFacingZ;
    float2 withinFacingZ;
};

// One drawn copy of a mesh: a draw takes InstanceBase + its instance index.
struct MeshInstance
{
    float4x4 world;
    // rgb: the surface color when it has no texture; a: its alpha, which a texture's alpha multiplies.
    float4 albedo;
    // x: the first matrix of its joints' palette in Palettes, y: how many joints it has (a skinned copy only);
    // z: its texture in meshTextures, NoMap when it has none.
    uint3 slots;
    // Below this alpha an opaque pass leaves the pixel out.
    float alphaCutoff;
    // rgb: the light the surface gives off, its strength in; a: 1 when the normal map holds the mesh's own normals, 0 when
    // it bends the tangent frame.
    float4 emission;
    // x metalness, y roughness, z how much the normal map bends, w how much the occlusion map darkens (PBR only).
    float4 surface;
    // Its maps in meshTextures, NoMap where it has none: x metalness and roughness, y normals, z occlusion, w emission.
    uint4 maps;
    // x: how far from the eye its vertices start morphing into its coarser level, y: how far they have all the way; no
    // morph when y is not past x. z: the edges meeting a coarser neighbour, as its low four bits - a vertex marked as on
    // one morphs all the way - and those meeting finer neighbours as the next four - a vertex on one stays. w: unused.
    float4 morph;
    // Its surface layers' tiles in meshTextures, NoMap past the last (PBR only).
    uint4 layerTiles;
    // Where the mesh's origin falls on its layers' hexes.
    LayerOrigin layerOrigin;
    // How far its layers' tiles run before they repeat, at their finest scale.
    float layerTileSize;
    // The map of its layers' shares in meshTextures, NoMap when it lays none.
    uint layerWeights;
    // 1 when its texture and maps are read with their edge texels going on, 0 when they repeat.
    uint clampsTextures;
    // Its ground's coloring in GroundColorings, NoMap when it has none (PBR only).
    uint groundColoring;
    // xyz: where the centre of its ground's ball is in the mesh's own space; w: 1 for a round ground, 0 for a flat one,
    // whose up is -Y.
    float4 groundCenter;
    // xyz: where the mesh's origin falls in the span its ground's finer relief repeats over; w: the span, in metres.
    float4 groundDetailPlace;

    float4 Placed(float4 position)
    {
        return mul(position, world);
    }

    float3 Turned(float3 normal)
    {
        return mul(normal, (float3x3)world);
    }
};

// How a generated ground colors itself pixel by pixel (GroundColoringData): its colors in linear light, then where each
// change of them begins and ends.
struct GroundColoring
{
    float4 grass;
    float4 earth;
    float4 rock;
    float4 snow;
    float4 sand;
    // Earth from, to; snow from, to - shares of the reach.
    float4 heights;
    // Rock from, to; snow slides from, to - steepnesses, one less the slope's cosine.
    float4 steepnesses;
    // Sand from, to - metres over the sea; the sea's level; 1 where there is a sea.
    float4 shore;
    // x: how far the ground reaches up or down, in metres.
    float4 reach;
    // Its finer relief: x the broadest bumps' wavelength, y their height, in metres; z how many octaves, none for none.
    float4 detail;
};

struct MESH_VERTEX
{
    float4 position : POSITION;
    float4 color : COLOR;
    float3 normal : NORMAL;
    float2 uv0 : TEXCOORD0;
    float2 uv1 : TEXCOORD1;
    float2 uv2 : TEXCOORD2;
    float2 uv3 : TEXCOORD3;
    float4 tan : TANGENT;
    float3 biTangent : BINORMAL0;
};

struct LIT_PIXEL
{
    float4 position : SV_POSITION;
    float3 viewPosition : TEXCOORD0;
    float3 viewNormal : NORMAL;
    // xyz: the mesh's tangent in view space, none where the mesh has none; w: which way its bitangent goes.
    float4 viewTangent : TANGENT0;
    float2 uv : TEXCOORD1;
    nointerpolation float4 albedo : COLOR0;
    nointerpolation uint texture : TEXCOORD2;
    nointerpolation float alphaCutoff : TEXCOORD3;
    // The copy's place in Instances, for what only some pixels read: its emission and its maps.
    nointerpolation uint instance : TEXCOORD4;
    // Where the pixel is in the mesh's own space, before it bends: what its surface layers and finer relief are laid by.
    float3 layerPosition : TEXCOORD5;
    // How far a morphing mesh has gone into its coarser level, 0 to 1: its maps are read that many levels coarser, so a
    // piece meets its coarser neighbour - whose maps hold half the texels a metre - at the same sharpness.
    float coarsening : TEXCOORD6;
};

// A see-through pixel's share of the two targets it is summed into.
struct WEIGHTED_PIXEL
{
    float4 accumulated : SV_TARGET0;
    float4 coverage : SV_TARGET1;
};

// A texture of the copy's read at the pixel, as many levels coarser as it has morphed: repeating, or its edge texels
// going on where the copy's maps end at its edges. The uv's change across the pixel is taken before the copies' ways
// part, which the change across a quad straddling two of them would not survive.
float4 ReadOf(uint texture, LIT_PIXEL input)
{
    float coarser = exp2(input.coarsening);
    float2 alongX = ddx(input.uv) * coarser;
    float2 alongY = ddy(input.uv) * coarser;
    if (Instances[input.instance].clampsTextures != 0u)
    {
        return meshTextures[NonUniformResourceIndex(texture)].SampleGrad(clampedSampleType, input.uv, alongX, alongY);
    }

    return meshTextures[NonUniformResourceIndex(texture)].SampleGrad(sampleType, input.uv, alongX, alongY);
}

float4 SurfaceOf(LIT_PIXEL input)
{
    return ReadOf(input.texture, input);
}

float4 MapOf(uint map, LIT_PIXEL input, float4 none)
{
    return map == NoMap ? none : ReadOf(map, input);
}

// The light the surface gives off at the pixel, in linear light: its map - read through an sRGB format, decoded as it is
// read - times its color and strength.
float3 EmissionOf(LIT_PIXEL input)
{
    MeshInstance copy = Instances[input.instance];
    return copy.emission.rgb * MapOf(copy.maps.w, input, float4(1.0f, 1.0f, 1.0f, 1.0f)).rgb;
}

// The surface's own color in linear light: its texture - read through an sRGB format, decoded as it is read - or its
// color, decoded from sRGB; its alpha times the color's.
float4 BaseColorOf(LIT_PIXEL input)
{
    return input.texture == NoMap
        ? float4(Linear(input.albedo.rgb), input.albedo.a)
        : SurfaceOf(input) * float4(1.0f, 1.0f, 1.0f, input.albedo.a);
}

// A masked surface's pixel left out where its texel's alpha, times the copy's, is below the cutoff. Only masked passes
// call it - a discard anywhere in a shader turns off the early depth test - and after their lighting, which takes
// derivatives a pixel left out of its quad would make undefined.
void CutOut(LIT_PIXEL input, float surfaceAlpha)
{
    clip(surfaceAlpha * input.albedo.a - input.alphaCutoff);
}

// The surface's normal, unit length; turned over when the eye sees the back of the triangle - a two-sided surface's back
// lit as its front. Which side is seen comes from how the position changes across the pixel, not from the normal: a
// smooth normal leans away from the eye on a slope still seen from the front, and turning it there lit it from below.
float3 FacingNormal(float3 normal, float3 toEye, float3 position)
{
    float3 n = dot(normal, normal) > 1e-8f ? normalize(normal) : toEye;
    float3 across = cross(ddx(position), ddy(position));
    float3 seen = dot(across, toEye) < 0.0f ? -across : across;
    return dot(n, seen) < 0.0f ? -n : n;
}

MeshInstance InstanceOf(uint instanceId)
{
    return Instances[InstanceBase + instanceId];
}

// How far a vertex has moved to where the mesh's coarser level puts it, 0 to 1: by its distance from the eye, where it
// stands before it moves - the same for every piece sharing it; all the way on an edge - edges, its bits - meeting a
// coarser neighbour, not at all on one meeting finer neighbours, whose edges lie on it.
float MorphAt(MeshInstance instance, float4 position, uint edges)
{
    if (instance.morph.y <= instance.morph.x)
    {
        return 0.0f;
    }

    uint marked = uint(instance.morph.z);
    if ((edges & marked) != 0u)
    {
        return 1.0f;
    }

    if ((edges & (marked >> 4)) != 0u)
    {
        return 0.0f;
    }

    float distance = length(mul(instance.Placed(position), view).xyz);
    return saturate((distance - instance.morph.x) / (instance.morph.y - instance.morph.x));
}

// A vertex of a copy, at a position and with a normal and a tangent already in the mesh's own space; a morphing mesh's
// moved by how far toward its coarser level its distance takes it - all the way on an edge of edges meeting a coarser
// neighbour.
LIT_PIXEL LitOf(MeshInstance instance, uint at, float4 position, float3 normal, float4 tangent, float2 uv, float3 morph,
    uint edges)
{
    LIT_PIXEL output;
    float morphed = MorphAt(instance, position, edges);
    position.xyz += morph * morphed;
    output.coarsening = morphed;
    float4 placed = instance.Placed(position);
    output.position = mul(placed, viewProjection);
    output.viewPosition = mul(placed, view).xyz;
    output.viewNormal = mul(instance.Turned(normal), (float3x3)view);
    // A mirrored copy turns its normal's cross with its tangent the other way, but not its bitangent.
    float mirrored = determinant((float3x3)instance.world) < 0.0f ? -1.0f : 1.0f;
    output.viewTangent = float4(mul(instance.Turned(tangent.xyz), (float3x3)view), tangent.w * mirrored);
    output.uv = uv;
    output.albedo = instance.albedo;
    output.texture = instance.slots.z;
    output.alphaCutoff = instance.alphaCutoff;
    output.instance = at;
    output.layerPosition = position.xyz;
    return output;
}

[shader("vertex")]
LIT_PIXEL Lit_VS(MESH_VERTEX input, uint instanceId : SV_InstanceID)
{
    // A morphing mesh carries how far each vertex moves in its second and third texture coordinates, and the edges it is
    // on, as bits, last.
    return LitOf(InstanceOf(instanceId), InstanceBase + instanceId, float4(input.position.xyz, 1.0f), input.normal,
        input.tan, input.uv0, float3(input.uv1, input.uv2.x), uint(input.uv2.y));
}

// The vertex goes where its joints carry it first, then the copy places it.
[shader("vertex")]
LIT_PIXEL LitSkinned_VS(SKINNED_VERTEX input, uint instanceId : SV_InstanceID)
{
    MeshInstance instance = InstanceOf(instanceId);
    float4x4 skin = SkinOf(Palettes + instance.slots.x, instance.slots.y, input.jointIndices,
        input.jointWeights);
    return LitOf(instance, InstanceBase + instanceId, mul(float4(input.position.xyz, 1.0f), skin),
        mul(input.normal, (float3x3)skin), float4(mul(input.tan.xyz, (float3x3)skin), input.tan.w), input.uv0,
        float3(0.0f, 0.0f, 0.0f), 0u);
}

// A see-through pixel, in any order with the others over it (weighted blended order-independent transparency, McGuire
// and Bavoil 2013): its color and alpha, weighted, summed into the first target; its alpha laid over the coverage in the
// second, 1 - the product of (1 - alpha). The weight, their equation (7), favours the near layers at the scale of metres;
// it stops at 300 and a layer's light at 16, so a dozen bright layers at the eye still fit a half float.
WEIGHTED_PIXEL Weighted(float3 lit, float alpha, float viewDepth)
{
    float depth = abs(viewDepth);
    float weight = alpha * clamp(10.0f / (1e-5f + pow(depth / 5.0f, 2.0f) + pow(depth / 200.0f, 6.0f)), 1e-2f, 3e2f);
    WEIGHTED_PIXEL output;
    output.accumulated = float4(min(lit, 16.0f) * alpha, alpha) * weight;
    output.coverage = float4(alpha, 0.0f, 0.0f, alpha);
    return output;
}
