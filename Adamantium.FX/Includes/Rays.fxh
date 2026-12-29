// Rays through the scene's copies: sending one, and what it met. Included after MeshPixel.fxh, whose copies these are.

#include "MeshVertices.fxh"

// The mesh of a copy as it is drawn, for what a ray reads where it meets a triangle.
struct RayMesh
{
    float* vertices;
    uint* indices;
    // Where the vertices of a mesh its joints bend stood in the previous pose; none for any other mesh.
    float* previousVertices;
    // Not 0: seen through by its alpha, not cut out by it.
    uint isSeeThrough;
    // Not 0: lit by the PBR model, else by the simple one.
    uint isPhysical;
    // Which of its triangles are not drawn: 1 those that turn clockwise as the ray sees them, -1 the others, 0 none.
    float culledTurn;
    uint reserved;
};

RaytracingAccelerationStructure RayScene;
// The copies the scene is built of, in its order - those out of the view too -, and the mesh of each.
MeshInstance* RayCopies;
RayMesh* RayMeshes;

// What a ray met, in the space the copies are placed in.
struct RayHit
{
    // How far along the ray, in lengths of its direction.
    float distance;
    // The copy's place in RayCopies.
    uint instance;
    // Of the mesh's triangles, in the order of its indices.
    uint triangle;
    // Where on the triangle, by its corners.
    float2 barycentrics;
    float3 position;
    // Square to the triangle, away from who sees it turn clockwise. Of unit length.
    float3 across;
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

// The place on a copy's mesh where a ray met it, and the same place as it was in the previous pose.
void PlacesOnMesh(RayHit hit, out float3 now, out float3 previous)
{
    now = CornersAt(hit.instance, hit.triangle, hit.barycentrics).ThreeOf(0);
    RayMesh mesh = RayMeshes[hit.instance];
    previous = now;
    if (mesh.previousVertices != nullptr)
    {
        uint* indices = mesh.indices + hit.triangle * 3;
        previous = ThreeAt(mesh.previousVertices + indices[0] * 3) * (1.0f - hit.barycentrics.x - hit.barycentrics.y)
            + ThreeAt(mesh.previousVertices + indices[1] * 3) * hit.barycentrics.x
            + ThreeAt(mesh.previousVertices + indices[2] * 3) * hit.barycentrics.y;
    }
}

// The alpha of a copy's color where a ray meets it.
float AlphaAt(uint instance, uint triangle, float2 barycentrics)
{
    MeshInstance copy = RayCopies[instance];
    if (copy.slots.z == NoMap)
    {
        return copy.albedo.a;
    }

    float2 uv = CornersAt(instance, triangle, barycentrics).TwoOf(TexturePlace);
    return copy.albedo.a * meshTextures[NonUniformResourceIndex(copy.slots.z)].SampleLevel(sampleType, uv, 0.0f).a;
}

// Whether the texel of a copy a ray meets is there: of a masked one as CutOut decides for a pixel, of one seen through
// while there is anything of it to see.
bool IsThere(uint instance, uint triangle, float2 barycentrics)
{
    if (RayMeshes[instance].isSeeThrough != 0)
    {
        return AlphaAt(instance, triangle, barycentrics) >= 1.0f / 512.0f;
    }

    float cutoff = RayCopies[instance].alphaCutoff;
    return cutoff <= 0.0f || AlphaAt(instance, triangle, barycentrics) >= cutoff;
}

// The nearest thing the ray meets; false when it meets nothing. Only what is there of a copy stops a ray.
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
    hit.barycentrics = query.CommittedTriangleBarycentrics();
    MeshInstance copy = RayCopies[hit.instance];
    RayCorners corners = CornersAt(hit.instance, hit.triangle, hit.barycentrics);
    // From the triangle and not along the ray: nearer to where it is.
    hit.position = copy.Placed(float4(corners.ThreeOf(0), 1.0f)).xyz;
    float3 first = ThreeAt(corners.first);
    float3 across = cross(copy.Turned(ThreeAt(corners.second) - first), copy.Turned(ThreeAt(corners.third) - first));
    // Made short first: a small triangle's square does not fit a float.
    across /= max(max(abs(across.x), max(abs(across.y), abs(across.z))), 1e-37f);
    hit.across = across / max(length(across), 1e-10f);
    hit.normal = copy.TurnedNormal(corners.ThreeOf(NormalPlace));
    float3 tangent = copy.Turned(corners.ThreeOf(TangentPlace));
    float mirrored = determinant((float3x3)copy.world) < 0.0f ? -1.0f : 1.0f;
    hit.tangent = float4(tangent, corners.first[TangentPlace + 3] * mirrored);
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

// How much of a light gets through to where the ray starts, a share: what is seen through takes its alpha's. A triangle
// casts its shadow from both sides, the one that is not drawn too: a wall seen from its back still shades the room.
float ShareThrough(RayDesc ray)
{
    float share = 1.0f;
    RayQuery<RAY_FLAG_SKIP_PROCEDURAL_PRIMITIVES | RAY_FLAG_ACCEPT_FIRST_HIT_AND_END_SEARCH> query;
    query.TraceRayInline(RayScene, RAY_FLAG_NONE, 0xFF, ray);
    while (query.Proceed())
    {
        uint instance = query.CandidateInstanceID();
        uint triangle = query.CandidatePrimitiveIndex();
        float2 barycentrics = query.CandidateTriangleBarycentrics();
        if (RayMeshes[instance].isSeeThrough != 0)
        {
            share *= 1.0f - saturate(AlphaAt(instance, triangle, barycentrics));
        }
        else if (IsThere(instance, triangle, barycentrics))
        {
            query.CommitNonOpaqueTriangleHit();
        }
    }

    return query.CommittedStatus() == COMMITTED_TRIANGLE_HIT ? 0.0f : share;
}
