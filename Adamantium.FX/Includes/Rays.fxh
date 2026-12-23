// Rays through the scene's copies: sending one, and what it met. Included after MeshPixel.fxh, whose copies these are:
// the scene is built of them in the order of Instances.

#include "MeshVertices.fxh"

// The mesh of a copy as it is drawn, for what a ray reads where it meets a triangle.
struct RayMesh
{
    float* vertices;
    uint* indices;
};

RaytracingAccelerationStructure RayScene;
// One for each copy, in the order of Instances.
RayMesh* RayMeshes;

// What a ray met, in the space the copies are placed in.
struct RayHit
{
    // How far along the ray, in lengths of its direction.
    float distance;
    // The copy's place in Instances.
    uint instance;
    // Of the mesh's triangles, in the order of its indices.
    uint triangle;
    // Of unit length, not turned to the ray.
    float3 normal;
    // xyz: the mesh's tangent, none where the mesh has none; w: which way its bitangent goes.
    float4 tangent;
    float2 uv;
};

// Where the corners of a mesh's triangle begin, and how much of each the point at the barycentrics is.
struct RayCorners
{
    float* first;
    float* second;
    float* third;
    float3 shares;

    float2 TwoOf(uint place)
    {
        return TwoAt(first + place) * shares.x + TwoAt(second + place) * shares.y + TwoAt(third + place) * shares.z;
    }

    float3 ThreeOf(uint place)
    {
        return ThreeAt(first + place) * shares.x + ThreeAt(second + place) * shares.y
            + ThreeAt(third + place) * shares.z;
    }
};

RayCorners CornersAt(uint instance, uint triangle, float2 barycentrics)
{
    RayMesh mesh = RayMeshes[instance];
    float* vertices = mesh.vertices;
    uint* indices = mesh.indices + triangle * 3;
    RayCorners corners;
    corners.first = vertices + indices[0] * VertexFloats;
    corners.second = vertices + indices[1] * VertexFloats;
    corners.third = vertices + indices[2] * VertexFloats;
    corners.shares = float3(1.0f - barycentrics.x - barycentrics.y, barycentrics);
    return corners;
}

// Whether the texel of a masked copy a ray meets is there, as CutOut decides for a pixel.
bool IsThere(uint instance, uint triangle, float2 barycentrics)
{
    MeshInstance copy = Instances[instance];
    float alpha = copy.albedo.a;
    if (copy.slots.z != NoMap)
    {
        float2 uv = CornersAt(instance, triangle, barycentrics).TwoOf(TexturePlace);
        alpha *= meshTextures[NonUniformResourceIndex(copy.slots.z)].SampleLevel(sampleType, uv, 0.0f).a;
    }

    return alpha >= copy.alphaCutoff;
}

// The nearest thing the ray meets; false when it meets nothing. Of a masked copy only what is left of it stops a ray.
bool FindNearest(RayDesc ray, out RayHit hit)
{
    hit = (RayHit)0;
    RayQuery<RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES> query;
    query.TraceRayInline(RayScene, RAY_FLAG_NONE, 0xFF, ray);
    while (query.Proceed())
    {
        if (IsThere(query.CandidateInstanceID(), query.CandidatePrimitiveIndex(),
            query.CandidateTriangleBarycentrics()))
        {
            query.CommitNonOpaqueTriangleHit();
        }
    }

    if (query.CommittedStatus() != COMMITTED_TRIANGLE_HIT)
    {
        return false;
    }

    hit.distance = query.CommittedRayT();
    hit.instance = query.CommittedInstanceID();
    hit.triangle = query.CommittedPrimitiveIndex();
    MeshInstance copy = Instances[hit.instance];
    RayCorners corners = CornersAt(hit.instance, hit.triangle, query.CommittedTriangleBarycentrics());
    hit.normal = copy.TurnedNormal(corners.ThreeOf(NormalPlace));
    float mirrored = determinant((float3x3)copy.world) < 0.0f ? -1.0f : 1.0f;
    hit.tangent = float4(copy.Turned(corners.ThreeOf(TangentPlace)), corners.first[TangentPlace + 3] * mirrored);
    hit.uv = corners.TwoOf(TexturePlace);
    return true;
}

// Whether anything is in the ray's way, whatever it is: sooner known than what is nearest.
bool IsBlocked(RayDesc ray)
{
    RayQuery<RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES | RAY_FLAG_ACCEPT_FIRST_HIT_AND_END_SEARCH> query;
    query.TraceRayInline(RayScene, RAY_FLAG_NONE, 0xFF, ray);
    while (query.Proceed())
    {
        if (IsThere(query.CandidateInstanceID(), query.CandidatePrimitiveIndex(),
            query.CandidateTriangleBarycentrics()))
        {
            query.CommitNonOpaqueTriangleHit();
        }
    }

    return query.CommittedStatus() == COMMITTED_TRIANGLE_HIT;
}
