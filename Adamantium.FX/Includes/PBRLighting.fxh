// The PBR lighting model: metalness and roughness, Cook-Torrance with the GGX distribution, Smith-Schlick geometry and
// Schlick's Fresnel, lit by every light and by its environment map - made of the scene's skybox, or white where it has
// none, the ambient light then its color. It works in linear light, the colors it is given decoded from sRGB. A light of
// strength 1 falling square on a white matt surface gives it 1, as the simple model does.

#include "Numbers.fxh"

// What the environment map's light is taken times: the skybox's strength, or the ambient light over a white map.
float3 EnvironmentIntensity;
// From view space to the world's turn, for looking the environment up along a normal or a reflection.
float4x4 WorldFromView;
// The light round each direction: what a matt surface facing it gathers.
TextureCube<float4> EnvironmentIrradiance;
// What is mirrored along each direction, by a rougher surface at each smaller level: roughness 0 at the first, 1 at the
// last.
TextureCube<float4> EnvironmentReflection;
SamplerState environmentSampler;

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

// The environment's light a matt surface gathers round its normal, given in view space.
float3 EnvironmentDiffuse(float3 n)
{
    float3 direction = normalize(mul(float4(n, 0.0f), WorldFromView).xyz);
    return EnvironmentIrradiance.SampleLevel(environmentSampler, direction, 0).rgb * EnvironmentIntensity;
}

// The environment's light mirrored along a reflection, given in view space, at a roughness: between the two levels of
// the nearest roughnesses.
float3 EnvironmentSpecular(float3 reflection, float rough)
{
    float width, height, levels;
    EnvironmentReflection.GetDimensions(0, width, height, levels);
    float3 direction = normalize(mul(float4(reflection, 0.0f), WorldFromView).xyz);
    return EnvironmentReflection.SampleLevel(environmentSampler, direction, saturate(rough) * (levels - 1.0f)).rgb
           * EnvironmentIntensity;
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
// as glTF bakes its maps against: the bitangent the normal crossed with the tangent, its way the tangent's w, running
// along v - which counts from the picture's top, so the map's green, pointing up the picture, bends against it. A mesh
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
                 + DirectLight(surface, input.viewPosition, input.position.xy);
    return float4(lit + EmissionOf(input), base.a);
}

// A PBR surface's linear light as the frame takes it.
float3 PBRInFrame(float3 lit)
{
    return LinearFrame != 0 ? lit : Srgb(lit);
}
