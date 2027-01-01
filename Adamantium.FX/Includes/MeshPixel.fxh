// A mesh's copies as the lit effects draw them: what each copy is, the vertex shaders that place it, and what a pixel
// reads of its surface. Both lighting models share it.

#include "ColorSpaces.fxh"
#include "Normals.fxh"
#include "Skinning.fxh"

// A map slot or texture index that names no texture.
static const uint NoMap = 0xFFFFFFFFu;

MeshInstance* Instances;
float4x4* Palettes;
uint InstanceBase;

float4x4 view;
float4x4 viewProjection;
SamplerState sampleType;
// Every texture of the resource heap - or of the shared texture set - by its slot there: the copies of one draw each name
// their own. A set of its own, which descriptor sets bind apart from the pass's other resources.
[[vk::binding(0, 1)]]
Texture2D meshTextures[];

// One drawn copy of a mesh: a draw takes InstanceBase + its instance index.
struct MeshInstance
{
    float4x4 world;
    // rgb: the surface color, which a texture's color multiplies, in sRGB; a: its alpha, which a texture's alpha
    // multiplies.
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

    float4 Placed(float4 position)
    {
        return mul(position, world);
    }

    float3 TurnedNormal(float3 normal)
    {
        return TurnNormal(normal, (float3x3)world);
    }

    // Along the surface, as a tangent is.
    float3 Turned(float3 way)
    {
        return mul(way, (float3x3)world);
    }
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
    // Alike to the last bit in every shader that places a vertex alike: what the depth pass leaves is tested against.
    [vk::invariant] float4 position : SV_POSITION;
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
};

// A see-through pixel's share of the two targets it is summed into.
struct WEIGHTED_PIXEL
{
    float4 accumulated : SV_TARGET0;
    float4 coverage : SV_TARGET1;
};

// Its texture in the copy's color, in linear light, its alpha the texture's own.
float4 SurfaceOf(LIT_PIXEL input)
{
    return meshTextures[NonUniformResourceIndex(input.texture)].Sample(sampleType, input.uv)
        * float4(Linear(input.albedo.rgb), 1.0f);
}

float4 MapOf(uint map, LIT_PIXEL input, float4 none)
{
    return map == NoMap ? none : meshTextures[NonUniformResourceIndex(map)].Sample(sampleType, input.uv);
}

// The light the surface gives off at the pixel, in linear light: its map - read through an sRGB format, decoded as it is
// read - times its color and strength.
float3 EmissionOf(LIT_PIXEL input)
{
    MeshInstance copy = Instances[input.instance];
    return copy.emission.rgb * MapOf(copy.maps.w, input, float4(1.0f, 1.0f, 1.0f, 1.0f)).rgb;
}

// The surface's own color in linear light: its color, decoded from sRGB, times its texture where it has one - read
// through an sRGB format, decoded as it is read; its alpha likewise.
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

// A normal, unit length, on the side of the triangle the eye sees; across is square to the triangle, either way.
float3 SeenNormal(float3 normal, float3 toEye, float3 across)
{
    float3 n = dot(normal, normal) > 1e-8f ? normalize(normal) : toEye;
    float3 seen = dot(across, toEye) < 0.0f ? -across : across;
    return dot(n, seen) < 0.0f ? -n : n;
}

// The surface's normal, unit length; turned over when the eye sees the back of the triangle - a two-sided surface's back
// lit as its front. Which side is seen comes from how the position changes across the pixel, not from the normal: a
// smooth normal leans away from the eye on a slope still seen from the front, and turning it there lit it from below.
float3 FacingNormal(float3 normal, float3 toEye, float3 position)
{
    return SeenNormal(normal, toEye, cross(ddx(position), ddy(position)));
}

MeshInstance InstanceOf(uint instanceId)
{
    return Instances[InstanceBase + instanceId];
}

// Where a vertex of a copy goes on the screen: worked out alike by every pass, so the depth one leaves is the depth another
// tests against.
float4 OnScreen(float4 placed)
{
    return mul(placed, viewProjection);
}

// A vertex of a copy, at a position and with a normal and a tangent already in the mesh's own space.
LIT_PIXEL LitOf(MeshInstance instance, uint at, float4 position, float3 normal, float4 tangent, float2 uv)
{
    LIT_PIXEL output;
    float4 placed = instance.Placed(position);
    output.position = OnScreen(placed);
    output.viewPosition = mul(placed, view).xyz;
    output.viewNormal = mul(instance.TurnedNormal(normal), (float3x3)view);
    // A mirrored copy turns its normal's cross with its tangent the other way, but not its bitangent.
    float mirrored = determinant((float3x3)instance.world) < 0.0f ? -1.0f : 1.0f;
    output.viewTangent = float4(mul(instance.Turned(tangent.xyz), (float3x3)view), tangent.w * mirrored);
    output.uv = uv;
    output.albedo = instance.albedo;
    output.texture = instance.slots.z;
    output.alphaCutoff = instance.alphaCutoff;
    output.instance = at;
    return output;
}

[shader("vertex")]
LIT_PIXEL Lit_VS(MESH_VERTEX input, uint instanceId : SV_InstanceID)
{
    return LitOf(InstanceOf(instanceId), InstanceBase + instanceId, float4(input.position.xyz, 1.0f), input.normal,
        input.tan, input.uv0);
}

// The vertex goes where its joints carry it first, then the copy places it.
[shader("vertex")]
LIT_PIXEL LitSkinned_VS(SKINNED_VERTEX input, uint instanceId : SV_InstanceID)
{
    MeshInstance instance = InstanceOf(instanceId);
    float4x4 skin = SkinOf(Palettes + instance.slots.x, instance.slots.y, input.jointIndices,
        input.jointWeights);
    return LitOf(instance, InstanceBase + instanceId, mul(float4(input.position.xyz, 1.0f), skin),
        TurnNormal(input.normal, (float3x3)skin), float4(mul(input.tan.xyz, (float3x3)skin), input.tan.w), input.uv0);
}

struct DEPTH_PIXEL
{
    [vk::invariant] float4 position : SV_POSITION;
};

// The vertex of Lit_VS, its place alone: for the depth.
[shader("vertex")]
DEPTH_PIXEL Depth_VS(MESH_VERTEX input, uint instanceId : SV_InstanceID)
{
    DEPTH_PIXEL output;
    output.position = OnScreen(InstanceOf(instanceId).Placed(float4(input.position.xyz, 1.0f)));
    return output;
}

// The vertex of LitSkinned_VS, its place alone: for the depth.
[shader("vertex")]
DEPTH_PIXEL DepthSkinned_VS(SKINNED_VERTEX input, uint instanceId : SV_InstanceID)
{
    MeshInstance instance = InstanceOf(instanceId);
    float4x4 skin = SkinOf(Palettes + instance.slots.x, instance.slots.y, input.jointIndices, input.jointWeights);
    DEPTH_PIXEL output;
    output.position = OnScreen(instance.Placed(mul(float4(input.position.xyz, 1.0f), skin)));
    return output;
}

// A see-through pixel, in any order with the others over it (weighted blended order-independent transparency, McGuire
// and Bavoil 2013): its color and alpha, weighted, summed into the first target; its alpha laid over the coverage in the
// second, 1 - the product of (1 - alpha). The weight, their equation (7), favours the near layers at the scale of metres;
// it stops at 300 and a layer's light at 16, so a dozen bright layers at the eye still fit a half float. How deep in
// the view it lies, as far as a half float goes, is laid over beside the coverage, as much as it covers: for what lies
// between the eye and it.
WEIGHTED_PIXEL Weighted(float3 lit, float alpha, float viewDepth)
{
    float depth = abs(viewDepth);
    float weight = alpha * clamp(10.0f / (1e-5f + pow(depth / 5.0f, 2.0f) + pow(depth / 200.0f, 6.0f)), 1e-2f, 3e2f);
    WEIGHTED_PIXEL output;
    output.accumulated = float4(min(lit, 16.0f) * alpha, alpha) * weight;
    output.coverage = float4(alpha, alpha * min(depth, 6e4f), 0.0f, alpha);
    return output;
}
