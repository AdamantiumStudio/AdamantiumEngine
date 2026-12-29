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

// How much of the light that comes from all round a surface mirrors to the eye: one bounce, and what the rough
// surface's further bounces give back of what it misses (Fdez-Aguera, "A Multiple-Scattering Microfacet Model for
// Real-Time Image-based Lighting", 2019), so a white surface sends back all it gets.
float3 MirroredShare(CookTorrance surface)
{
    float nv = max(dot(surface.n, surface.toEye), 1e-4f);
    float3 f0 = lerp(0.04f, surface.base, surface.metal);
    float2 share = EnvironmentShare(surface.rough, nv);
    float3 once = f0 * share.x + share.y;
    float missed = 1.0f - (share.x + share.y);
    float3 average = f0 + (1.0f - f0) / 21.0f;
    return once + once * average / (1.0f - missed * average) * missed;
}

// How much of it the surface scatters, of what it does not mirror.
float3 DiffuseShare(CookTorrance surface, float3 mirrored)
{
    return surface.base * (1.0f - surface.metal) * (1.0f - mirrored);
}

// The light from all round on a surface: what it gathers of the environment round its normal, and what it mirrors along
// its reflection, by the paths given. The surface's place is in view space.
float3 EnvironmentLight<P : ILightPath>(CookTorrance surface, float3 position, float occlusion, P path)
{
    float3 mirrored = MirroredShare(surface);
    float3 diffuse = DiffuseShare(surface, mirrored) * EnvironmentDiffuse(surface.n, position);
    float3 way = reflect(-surface.toEye, surface.n);
    // The map knows nothing of what is near, and the occlusion stands for that.
    float3 image = EnvironmentSpecular(way, position, surface.rough) * occlusion;
    return diffuse * occlusion + path.Mirrored(image, way, position, surface.rough) * mirrored;
}

// The same with the environment alone all round.
float3 EnvironmentLight(CookTorrance surface, float3 position, float occlusion)
{
    ClearPath path;
    return EnvironmentLight(surface, position, occlusion, path);
}

// The normal seen, n, bent as its map says in the frame of the mesh's normal and tangent; false where there is no
// tangent across it.
bool BendByTangent(float3 n, float3 meshNormal, float4 meshTangent, float3 bent, out float3 bentNormal)
{
    bentNormal = n;
    float3 tangent = meshTangent.xyz - n * dot(n, meshTangent.xyz);
    if (dot(tangent, tangent) <= 1e-8f)
    {
        return false;
    }

    // The bitangent from the side the mesh faces, not the one seen: the back of a two-sided surface keeps its frame.
    tangent = normalize(tangent);
    float3 front = dot(meshNormal, n) < 0.0f ? -n : n;
    float3 bitangent = cross(front, tangent) * (meshTangent.w < 0.0f ? -1.0f : 1.0f);
    bentNormal = normalize(tangent * bent.x - bitangent * bent.y + n * bent.z);
    return true;
}

// The normal bent by a normal map in the frame the texture itself runs by, for a mesh without tangents: two ways along
// the surface, the second counterclockwise from the first round the normal, and how the texture's place changes by
// each.
float3 BendByTexture(float3 n, float3 first, float3 second, float2 byFirst, float2 bySecond, float3 bent)
{
    float3 overFirst = cross(second, n);
    float3 overSecond = cross(n, first);
    float3 t = overFirst * byFirst.x + overSecond * bySecond.x;
    float3 b = overFirst * byFirst.y + overSecond * bySecond.y;
    float scale = rsqrt(max(max(dot(t, t), dot(b, b)), 1e-20f));
    // The map's green points up the picture, against v.
    return normalize(t * scale * bent.x - b * scale * bent.y + n * bent.z);
}

// The normal facing the eye, bent by the normal map when there is one, in the frame of the mesh's tangent - MikkTSpace's,
// as glTF bakes its maps against: the bitangent the normal crossed with the tangent, its way the tangent's w, running
// along v - which counts from the picture's top, so the map's green, pointing up the picture, bends against it. A mesh
// without tangents has its frame found from how the position and the texture coordinates change across the pixel.
float3 NormalAt(LIT_PIXEL input, MeshInstance copy)
{
    float3 toEye = ToEyeFrom(input.viewPosition);
    if (copy.maps.y != NoMap && copy.emission.a > 0.5f)
    {
        // A map of the mesh's own normals turned as the copy is, then as the view, and blended with the mesh's by how much
        // the map counts.
        float3 own = MapOf(copy.maps.y, input, float4(0.5f, 0.5f, 1.0f, 1.0f)).xyz * 2.0f - 1.0f;
        float3 mapped = mul(copy.TurnedNormal(own), (float3x3)view);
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
    float3 byTangent;
    if (BendByTangent(n, input.viewNormal, input.viewTangent, bent, byTangent))
    {
        return byTangent;
    }

    // Down the screen first: what faces the eye turns that way as the normal has it.
    return BendByTexture(n, ddy(input.viewPosition), ddx(input.viewPosition), ddy(input.uv), ddx(input.uv), bent);
}

// A PBR pixel lit, in linear light, by what comes to it along the paths given; its alpha with it.
float4 LitPBR<P : ILightPath>(LIT_PIXEL input, float4 base, P path)
{
    MeshInstance copy = Instances[input.instance];
    float4 metalRough = MapOf(copy.maps.x, input, float4(1.0f, 1.0f, 1.0f, 1.0f));
    float occlusion = lerp(1.0f, MapOf(copy.maps.z, input, float4(1.0f, 1.0f, 1.0f, 1.0f)).r, copy.surface.w);
    CookTorrance surface;
    surface.base = base.rgb;
    surface.metal = saturate(copy.surface.x * metalRough.b);
    surface.rough = saturate(copy.surface.y * metalRough.g);
    surface.n = NormalAt(input, copy);
    surface.toEye = ToEyeFrom(input.viewPosition);
    float3 lit = EnvironmentLight(surface, input.viewPosition, occlusion, path)
                 + DirectLight(surface, input.viewPosition, input.position.xy, path);
    return float4(lit + EmissionOf(input), base.a);
}
