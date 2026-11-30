// The skybox round a scene: drawn behind it, and made into the environment map its PBR surfaces take their light from,
// every face of a level in one draw.

#include "Includes/Numbers.fxh"
#include "Includes/ColorSpaces.fxh"
#include "Includes/FullscreenTriangle.fxh"

// The directions each light of the environment map is gathered from.
static const uint Samples = 256;

// The scene's skybox, in linear light, and how bright it is taken as a background.
TextureCube<float4> Skybox;
SamplerState skyboxSampler;
float SkyboxStrength;
// From view space to the world's turn, for the pixel's ray.
float4x4 WorldFromView;
// The inverse of the projection's x and y scales, for the pixel's ray in perspective.
float2 InverseScale;
// 1 for a flat view, whose every ray goes straight ahead.
uint FlatView;
// One over the width of the environment map's level drawn, and the roughness that level mirrors at.
float FaceStep;
float Roughness;

// A pixel of one face of the environment map's level drawn.
struct FACE_PIXEL
{
    float4 position : SV_POSITION;
    // The face drawn into, and the same for the pixel shader to read.
    uint layer : SV_RenderTargetArrayIndex;
    nointerpolation uint face : TEXCOORD0;
};

// The triangle over the level once a face, each instance into the face of its number.
[shader("vertex")]
FACE_PIXEL Faces_VS(uint vertexId : SV_VertexID, uint instance : SV_InstanceID)
{
    float2 corner = float2((vertexId << 1) & 2, vertexId & 2) * 2.0f - 1.0f;
    FACE_PIXEL output;
    output.position = float4(corner, 0.0f, 1.0f);
    output.layer = instance;
    output.face = instance;
    return output;
}

// The skybox along the pixel's direction, as the frame takes it: its light into a linear frame, which the tone curve
// brings to the screen with the scene over it; as the screen shows it into any other.
[shader("fragment")]
float4 Background_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    // The pixel's ray in view space from the projection's scale alone - no far plane, which may lie all but at infinity -
    // then turned to the world.
    float3 ray = FlatView != 0 ? float3(0.0f, 0.0f, 1.0f) : float3(input.clip * InverseScale, 1.0f);
    float3 direction = normalize(mul(float4(ray, 0.0f), WorldFromView).xyz);
    float3 light = Skybox.SampleLevel(skyboxSampler, direction, 0).rgb * SkyboxStrength;
    return float4(LinearFrame != 0 ? light : Srgb(light), 1.0f);
}

// The direction through a place on a cube's face, 0 to 1 across it and down from its top, as Vulkan's cube sampling
// lays the faces out: +X, -X, +Y, -Y, +Z, -Z.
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

// The skybox along a direction a sample of the density given stands for: read at the level whose texels are as wide as
// the share of the sphere the sample covers, so a few samples of a sharp skybox add up without speckles (Colbert and
// Krivanek, "GPU-Based Importance Sampling", GPU Gems 3, 2007).
float3 SkyboxAlong(float3 direction, float density)
{
    float width, height, levels;
    Skybox.GetDimensions(0, width, height, levels);
    float sampleShare = 1.0f / (Samples * max(density, 1e-6f));
    float texelShare = 4.0f * Pi / (6.0f * width * width);
    float level = clamp(0.5f * log2(sampleShare / texelShare) + 1.0f, 0.0f, levels - 1.0f);
    return Skybox.SampleLevel(skyboxSampler, direction, level).rgb;
}

// The skybox's light round a normal, weighted by how square it falls: what a matt white surface sends back.
[shader("fragment")]
float4 Irradiance_PS(FACE_PIXEL input) : SV_TARGET
{
    float3 normal = CubeDirectionOf(input.face, input.position.xy * FaceStep);
    float3 sum = 0.0f;
    for (uint i = 0; i < Samples; i++)
    {
        float2 h = Hammersley(i, Samples);
        float radius = sqrt(h.y);
        float around = 2.0f * Pi * h.x;
        float cosine = sqrt(1.0f - h.y);
        float3 local = float3(radius * cos(around), radius * sin(around), cosine);
        sum += SkyboxAlong(AroundNormal(local, normal), cosine / Pi);
    }

    return float4(sum / Samples, 1.0f);
}

// The skybox as a surface of the roughness mirrors it, looked at straight along its normal: the directions round the
// reflection the GGX distribution favours (Karis, "Real Shading in Unreal Engine 4", 2013).
[shader("fragment")]
float4 Reflection_PS(FACE_PIXEL input) : SV_TARGET
{
    float3 direction = CubeDirectionOf(input.face, input.position.xy * FaceStep);
    if (Roughness <= 0.0f)
    {
        return float4(Skybox.SampleLevel(skyboxSampler, direction, 0).rgb, 1.0f);
    }

    float a = Roughness * Roughness;
    float a2 = a * a;
    float3 sum = 0.0f;
    float weight = 0.0f;
    for (uint i = 0; i < Samples; i++)
    {
        float2 h = Hammersley(i, Samples);
        float around = 2.0f * Pi * h.x;
        float cosTheta = sqrt((1.0f - h.y) / (1.0f + (a2 - 1.0f) * h.y));
        float sinTheta = sqrt(1.0f - cosTheta * cosTheta);
        float3 between = AroundNormal(float3(sinTheta * cos(around), sinTheta * sin(around), cosTheta), direction);
        float3 toLight = 2.0f * dot(direction, between) * between - direction;
        float nl = dot(direction, toLight);
        if (nl > 0.0f)
        {
            // With the view along the normal, the density of a reflected direction is the distribution's over four.
            float d = cosTheta * cosTheta * (a2 - 1.0f) + 1.0f;
            float density = a2 / (Pi * d * d) / 4.0f;
            sum += SkyboxAlong(toLight, density) * nl;
            weight += nl;
        }
    }

    return float4(sum / max(weight, 1e-4f), 1.0f);
}

technique Skybox
{
    pass Background
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Background_PS;
    }

    pass Irradiance
    {
        VertexShader = Faces_VS;
        PixelShader = Irradiance_PS;
    }

    pass Reflection
    {
        VertexShader = Faces_VS;
        PixelShader = Reflection_PS;
    }
}
