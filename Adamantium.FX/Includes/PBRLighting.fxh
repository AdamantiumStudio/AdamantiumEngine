// The PBR lighting model: metalness and roughness, Cook-Torrance with the GGX distribution, Smith-Schlick geometry and
// Schlick's Fresnel, lit by every light and by its environment - the scene's sky, or its ambient light from every side
// alike where it has none. It works in linear light, the colors it is given decoded from sRGB. A light of strength 1
// falling square on a white matt surface gives it 1, as the simple model does.

#include "SkyPicture.fxh"

// Whether the scene has a sky the environment's pictures were made of: 0 none, else its kind.
uint Sky;
float SkyStrength;
// From view space to the world's turn, for looking the sky up along a normal or a reflection.
float4x4 WorldFromView;
// The sky's light round a normal, in meshTextures: what a matt surface gets from it.
uint SkyIrradiance;
static const uint SkyReflectionLevels = 6;

// The sky mirrored by ever rougher surfaces, roughness 0, 0.2 ... 1, in meshTextures.
uint SkyReflections[SkyReflectionLevels];

// A picture of the whole sky read at a direction. The sampler repeats, which wraps round the vertical as it should but
// would blend straight up with straight down, so the place is kept half a row inside the top and the bottom.
float3 SkyPictureAt(uint map, float3 direction)
{
    float width, height;
    meshTextures[NonUniformResourceIndex(map)].GetDimensions(width, height);
    float2 place = SkyPlaceOf(direction);
    place.y = clamp(place.y, 0.5f / height, 1.0f - 0.5f / height);
    return meshTextures[NonUniformResourceIndex(map)].SampleLevel(sampleType, place, 0).rgb;
}

// The environment's light a matt surface gathers round its normal, given in view space.
float3 EnvironmentDiffuse(float3 n)
{
    return Sky != 0
        ? SkyPictureAt(SkyIrradiance, normalize(mul(float4(n, 0.0f), WorldFromView).xyz)) * SkyStrength
        : Ambient;
}

// The environment's light mirrored along a reflection, given in view space, at a roughness: from the two pictures of the
// nearest roughnesses.
float3 EnvironmentSpecular(float3 reflection, float rough)
{
    if (Sky == 0)
    {
        return Ambient;
    }

    float3 direction = normalize(mul(float4(reflection, 0.0f), WorldFromView).xyz);
    float level = saturate(rough) * (SkyReflectionLevels - 1);
    uint low = (uint)floor(level);
    uint high = min(low + 1, SkyReflectionLevels - 1);
    float3 a = SkyPictureAt(SkyReflections[low], direction);
    float3 b = SkyPictureAt(SkyReflections[high], direction);
    return lerp(a, b, level - low) * SkyStrength;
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

// The environment's light on a surface: what it gathers round its normal, and what it mirrors along its reflection -
// one bounce, and what the rough surface's further bounces give back of what it misses (Fdez-Aguera, "A
// Multiple-Scattering Microfacet Model for Real-Time Image-based Lighting", 2019), so a white surface sends back all it
// gets; the rest of the light is left to the diffuse part.
float3 EnvironmentLight(CookTorrance surface, float occlusion)
{
    float nv = max(dot(surface.n, surface.toEye), 1e-4f);
    float3 f0 = lerp(0.04f, surface.base, surface.metal);
    float2 share = EnvironmentShare(surface.rough, nv);
    float3 once = f0 * share.x + share.y;
    float missed = 1.0f - (share.x + share.y);
    float3 average = f0 + (1.0f - f0) / 21.0f;
    float3 mirrored = once + once * average / (1.0f - missed * average) * missed;
    float3 diffuse = surface.base * (1.0f - surface.metal) * (1.0f - mirrored) * EnvironmentDiffuse(surface.n);
    float3 specular = EnvironmentSpecular(reflect(-surface.toEye, surface.n), surface.rough) * mirrored;
    return (diffuse + specular) * occlusion;
}

// The normal facing the eye, bent by the normal map when there is one, in the frame of the mesh's tangent - MikkTSpace's,
// as glTF bakes its maps against: the bitangent the normal crossed with the tangent, its way the tangent's w. A mesh
// without tangents has its frame found from how the position and the texture coordinates change across the pixel.
float3 NormalAt(LIT_PIXEL input, MeshInstance copy)
{
    float3 n = FacingNormal(input.viewNormal, normalize(-input.viewPosition));
    if (copy.maps.y == NoMap)
    {
        return n;
    }

    float3 bent = MapOf(copy.maps.y, input.uv, float4(0.5f, 0.5f, 1.0f, 1.0f)).xyz * 2.0f - 1.0f;
    bent.xy *= copy.surface.z;
    float3 tangent = input.viewTangent.xyz - n * dot(n, input.viewTangent.xyz);
    if (dot(tangent, tangent) > 1e-8f)
    {
        tangent = normalize(tangent);
        float3 bitangent = cross(n, tangent) * (input.viewTangent.w < 0.0f ? -1.0f : 1.0f);
        return normalize(tangent * bent.x + bitangent * bent.y + n * bent.z);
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
    return normalize(t * scale * bent.x - b * scale * bent.y + n * bent.z);
}

// A PBR pixel lit, in linear light, its alpha with it.
float4 LitPBR(LIT_PIXEL input, float4 base)
{
    MeshInstance copy = Instances[input.instance];
    float4 metalRough = MapOf(copy.maps.x, input.uv, float4(1.0f, 1.0f, 1.0f, 1.0f));
    float occlusion = lerp(1.0f, MapOf(copy.maps.z, input.uv, float4(1.0f, 1.0f, 1.0f, 1.0f)).r, copy.surface.w);
    CookTorrance surface;
    surface.base = base.rgb;
    surface.metal = saturate(copy.surface.x * metalRough.b);
    surface.rough = saturate(copy.surface.y * metalRough.g);
    surface.n = NormalAt(input, copy);
    surface.toEye = normalize(-input.viewPosition);
    float3 lit = EnvironmentLight(surface, occlusion)
                 + DirectLight(surface, input.viewPosition, surface.n, input.position.xy);
    return float4(lit + EmissionOf(input), base.a);
}

// A PBR surface's linear light as the frame takes it.
float3 PBRInFrame(float3 lit)
{
    return LinearFrame != 0 ? lit : Srgb(lit);
}
