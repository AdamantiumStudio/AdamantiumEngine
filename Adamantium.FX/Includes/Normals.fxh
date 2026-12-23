// How a surface's normal turns with it.
#pragma once

// A normal of a mesh placed by the matrix, of unit length, or none where the mesh has none. Stretched one way, a
// surface leans the other: its normal goes by the planes the axes make, not by the axes as its tangent does.
float3 TurnNormal(float3 normal, float3x3 placing)
{
    // By the largest of them, or the planes of a star's axes are past what a float holds.
    float3 largest = max(abs(placing[0]), max(abs(placing[1]), abs(placing[2])));
    placing /= max(max(largest.x, max(largest.y, largest.z)), 1e-30f);
    float3 planeX = cross(placing[1], placing[2]);
    float3 planeY = cross(placing[2], placing[0]);
    float3 planeZ = cross(placing[0], placing[1]);
    float3 turned = normal.x * planeX + normal.y * planeY + normal.z * planeZ;
    float squared = dot(turned, turned);
    if (squared == 0.0f)
    {
        return 0.0f;
    }

    // Mirrored, the planes face the other way, but what is outside stays outside.
    return turned * ((dot(placing[2], planeZ) < 0.0f ? -1.0f : 1.0f) / sqrt(squared));
}
