// The faces of a cube as they are drawn into.
#pragma once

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
