// Light gathered from a cube by samples: the directions round a normal, and the level each sample reads.

#include "Numbers.fxh"

// The directions a light is gathered from.
static const uint Samples = 256;

// A direction given round +Z, turned to stand round the normal.
float3 AroundNormal(float3 local, float3 normal)
{
    float3 up = abs(normal.y) < 0.999f ? float3(0.0f, 1.0f, 0.0f) : float3(1.0f, 0.0f, 0.0f);
    float3 tangent = normalize(cross(up, normal));
    float3 bitangent = cross(normal, tangent);
    return tangent * local.x + bitangent * local.y + normal * local.z;
}

// The level of a cube a sample of the density given reads: its texels are as wide as the share of the sphere the sample
// covers, so a few samples of a sharp cube add up without speckles (Colbert and Krivanek, "GPU-Based Importance
// Sampling", GPU Gems 3, 2007).
float CubeLevelOf(TextureCube<float4> cube, float density)
{
    float width, height, levels;
    cube.GetDimensions(0, width, height, levels);
    float sampleShare = 1.0f / (Samples * max(density, 1e-6f));
    float texelShare = 4.0f * Pi / (6.0f * width * width);
    return clamp(0.5f * log2(sampleShare / texelShare) + 1.0f, 0.0f, levels - 1.0f);
}
