// The sky round a scene: drawn behind it, and made into the cubes the PBR surfaces take their light from - the light
// round each normal, and the sky mirrored at each roughness - a face at a time.

#include "Includes/Numbers.fxh"
#include "Includes/ColorSpaces.fxh"
#include "Includes/Sky.fxh"
#include "Includes/FullscreenTriangle.fxh"

// The directions each light of the cubes is gathered from.
static const uint SkySamples = 256;

// From view space to the world's turn, for the pixel's ray.
float4x4 WorldFromView;
// The inverse of the projection's x and y scales, for the pixel's ray in perspective.
float2 InverseScale;
// 1 for a flat view, whose every ray goes straight ahead.
uint FlatView;
// The cube's face drawn - +X, -X, +Y, -Y, +Z, -Z - one over its width at the level drawn, and the roughness it mirrors
// at.
uint SkyFace;
float SkyStep;
float SkyRoughness;

// The sky along the pixel's direction, as the frame takes it: its light into a linear frame, which the tone curve brings
// to the screen with the scene over it; as the screen shows it into any other.
[shader("fragment")]
float4 Background_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    // The pixel's ray in view space from the projection's scale alone - no far plane, which may lie all but at infinity -
    // then turned to the world.
    float3 ray = FlatView != 0 ? float3(0.0f, 0.0f, 1.0f) : float3(input.clip * InverseScale, 1.0f);
    float3 direction = normalize(mul(float4(ray, 0.0f), WorldFromView).xyz);
    float3 light = SkyLight(direction, false) * SkyStrength;
    return float4(LinearFrame != 0 ? light : Srgb(light), 1.0f);
}

// The direction through a place on a cube's face, 0 to 1 across it and down from its top, as Vulkan's cube sampling
// lays the faces out.
float3 CubeDirectionOf(uint face, float2 place)
{
    float2 at = place * 2.0f - 1.0f;
    switch (face)
    {
        case 0:
            return normalize(float3(1.0f, -at.y, -at.x));
        case 1:
            return normalize(float3(-1.0f, -at.y, at.x));
        case 2:
            return normalize(float3(at.x, 1.0f, at.y));
        case 3:
            return normalize(float3(at.x, -1.0f, -at.y));
        case 4:
            return normalize(float3(at.x, -at.y, 1.0f));
        default:
            return normalize(float3(-at.x, -at.y, -1.0f));
    }
}

float2 Hammersley(uint i, uint count)
{
    return float2(i / (float)count, reversebits(i) * 2.3283064365386963e-10f);
}

// A direction given round +Z, turned to stand round the normal.
float3 AroundNormal(float3 local, float3 normal)
{
    float3 up = abs(normal.y) < 0.999f ? float3(0.0f, 1.0f, 0.0f) : float3(1.0f, 0.0f, 0.0f);
    float3 tangent = normalize(cross(up, normal));
    float3 bitangent = cross(normal, tangent);
    return tangent * local.x + bitangent * local.y + normal * local.z;
}

// The sky's light round a normal, weighted by how square it falls: what a matt white surface sends back.
[shader("fragment")]
float4 Irradiance_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    float3 normal = CubeDirectionOf(SkyFace, input.position.xy * SkyStep);
    float3 sum = 0.0f;
    for (uint i = 0; i < SkySamples; i++)
    {
        float2 h = Hammersley(i, SkySamples);
        float radius = sqrt(h.y);
        float around = 2.0f * Pi * h.x;
        float3 local = float3(radius * cos(around), radius * sin(around), sqrt(1.0f - h.y));
        sum += SkyLight(AroundNormal(local, normal), true);
    }

    return float4(sum / SkySamples, 1.0f);
}

// The sky as a surface of the roughness mirrors it, looked at straight along its normal: the directions round the
// reflection the GGX distribution favours (Karis, "Real Shading in Unreal Engine 4", 2013).
[shader("fragment")]
float4 Reflection_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    float3 direction = CubeDirectionOf(SkyFace, input.position.xy * SkyStep);
    if (SkyRoughness <= 0.0f)
    {
        return float4(SkyLight(direction, false), 1.0f);
    }

    float a = SkyRoughness * SkyRoughness;
    float3 sum = 0.0f;
    float weight = 0.0f;
    for (uint i = 0; i < SkySamples; i++)
    {
        float2 h = Hammersley(i, SkySamples);
        float around = 2.0f * Pi * h.x;
        float cosTheta = sqrt((1.0f - h.y) / (1.0f + (a * a - 1.0f) * h.y));
        float sinTheta = sqrt(1.0f - cosTheta * cosTheta);
        float3 between = AroundNormal(float3(sinTheta * cos(around), sinTheta * sin(around), cosTheta), direction);
        float3 toLight = 2.0f * dot(direction, between) * between - direction;
        float nl = dot(direction, toLight);
        if (nl > 0.0f)
        {
            sum += SkyLight(toLight, true) * nl;
            weight += nl;
        }
    }

    return float4(sum / max(weight, 1e-4f), 1.0f);
}

technique Sky
{
    pass Background
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Background_PS;
    }

    pass Irradiance
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Irradiance_PS;
    }

    pass Reflection
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Reflection_PS;
    }
}
