// A mesh's copies drawn by meshlets: the task shader leaves out those out of view or turned away, the mesh shaders
// place the rest as Lit_VS and Depth_VS do. A group of the draw's x takes the next 32 meshlets of a copy, of its y the
// next copy. Included after MeshPixel.fxh, whose copies and pixels these are.

static const uint MeshletsPerTask = 32;
// As the engine's MeshletSet splits a mesh.
static const uint MeshletVertexLimit = 64;
static const uint MeshletTriangleLimit = 124;
// The floats of the engine's MeshVertex, and where in it what is lit by begins.
static const uint VertexFloats = 25;
static const uint NormalPlace = 7;
static const uint TexturePlace = 10;
static const uint TangentPlace = 18;

struct Meshlet
{
    // A sphere round its vertices: the middle and the radius.
    float4 sphere;
    // xyz: the way its triangles face on the whole; w: the cosine of the widest angle between that and one of theirs.
    float4 facing;
    uint firstVertex;
    uint firstTriangle;
    uint vertexCount;
    uint triangleCount;
};

Meshlet* Meshlets;
uint* MeshletVertices;
uint* MeshletTriangles;
// The mesh's vertices as they are drawn without meshlets, float by float: no layout rules come between.
float* VertexData;
uint MeshletCount;
// Which triangles are left out: 1 those that turn clockwise on the screen, -1 the others, 0 none.
float CulledTurn;
// Where CountMeshlets_TS counts the meshlets seen.
uint* DrawnMeshlets;
// Not 0: each meshlet in a color of its own, in place of the copy's.
uint ColorsMeshlets;

struct MeshletPayload
{
    // The copy's place in Instances.
    uint instance;
    uint meshlets[MeshletsPerTask];
};

groupshared MeshletPayload meshletPayload;
groupshared uint seenMeshlets;

// The point where the planes meet, homogeneous.
float4 MeetingOf(float4 a, float4 b, float4 c)
{
    return float4(dot(a.yzw, cross(b.yzw, c.yzw)), -dot(a.xzw, cross(b.xzw, c.xzw)),
        dot(a.xyw, cross(b.xyw, c.xyw)), -dot(a.xyz, cross(b.xyz, c.xyz)));
}

bool IsBehind(float4 plane, float4 sphere)
{
    return dot(plane.xyz, sphere.xyz) + plane.w < -1.001f * sphere.w * length(plane.xyz);
}

// In the mesh's own space, so that a copy stretched or mirrored is judged as it is seen. clip: what each coordinate on
// the screen is of a point.
bool IsSeen(Meshlet meshlet, float4x4 clip, float4 eye)
{
    float4 sphere = meshlet.sphere;
    if (IsBehind(clip[3] + clip[0], sphere) || IsBehind(clip[3] - clip[0], sphere)
        || IsBehind(clip[3] + clip[1], sphere) || IsBehind(clip[3] - clip[1], sphere)
        || IsBehind(clip[2], sphere) || IsBehind(clip[3] - clip[2], sphere))
    {
        return false;
    }

    if (CulledTurn == 0.0f || meshlet.facing.w <= 0.0f)
    {
        return true;
    }

    // From the sphere to the eye - of a flat view, toward it - the way the triangles left out face away from it.
    float3 toEye = CulledTurn * (eye.xyz - eye.w * sphere.xyz);
    // Made short: the square of what it is for a copy as large as a planet does not fit a float.
    float3 size = abs(toEye);
    float longest = max(max(size.x, size.y), size.z);
    float shorter = longest > 0.0f ? 1.0f / longest : 1.0f;
    toEye *= shorter;
    float along = dot(toEye, meshlet.facing.xyz);
    float across = sqrt(max(dot(toEye, toEye) - along * along, 0.0f));
    float spread = sqrt(max(1.0f - meshlet.facing.w * meshlet.facing.w, 0.0f));
    // Even the triangle leaning furthest, at the sphere's near side, is turned away; a hair less, for the rounding.
    return along <= 0.0f || along * meshlet.facing.w - across * spread
        <= 1.001f * shorter * abs(eye.w) * sphere.w + 1e-3f * length(toEye);
}

// Leaves in seenMeshlets which of the group's meshlets are seen, a bit each.
void FindSeen(uint thread, uint first, uint instance)
{
    if (thread == 0)
    {
        seenMeshlets = 0;
    }

    GroupMemoryBarrierWithGroupSync();
    if (first + thread < MeshletCount)
    {
        float4x4 clip = transpose(mul(Instances[instance].world, viewProjection));
        if (IsSeen(Meshlets[first + thread], clip, MeetingOf(clip[0], clip[1], clip[3])))
        {
            InterlockedOr(seenMeshlets, 1u << thread);
        }
    }

    GroupMemoryBarrierWithGroupSync();
}

[shader("amplification")]
[numthreads(MeshletsPerTask, 1, 1)]
void Meshlets_TS(uint thread : SV_GroupThreadID, uint3 group : SV_GroupID)
{
    uint first = group.x * MeshletsPerTask;
    uint instance = InstanceBase + group.y;
    FindSeen(thread, first, instance);
    // In the order they are in, every time: what lies at one depth is drawn alike in every frame.
    if (thread == 0)
    {
        uint count = 0;
        meshletPayload.instance = instance;
        for (uint left = seenMeshlets; left != 0; left &= left - 1)
        {
            meshletPayload.meshlets[count++] = first + firstbitlow(left);
        }
    }

    GroupMemoryBarrierWithGroupSync();
    DispatchMesh(countbits(seenMeshlets), 1, 1, meshletPayload);
}

// Counts the meshlets Meshlets_TS lets through and draws none. Apart from it: a task shader that writes to memory, even
// one that skips the write, takes the graphics card longer.
[shader("amplification")]
[numthreads(MeshletsPerTask, 1, 1)]
void CountMeshlets_TS(uint thread : SV_GroupThreadID, uint3 group : SV_GroupID)
{
    FindSeen(thread, group.x * MeshletsPerTask, InstanceBase + group.y);
    if (thread == 0)
    {
        InterlockedAdd(DrawnMeshlets[0], countbits(seenMeshlets));
    }

    DispatchMesh(0, 1, 1, meshletPayload);
}

uint3 CornersOf(Meshlet meshlet, uint triangle)
{
    uint packed = MeshletTriangles[meshlet.firstTriangle + triangle];
    return uint3(packed & 0xFF, (packed >> 8) & 0xFF, (packed >> 16) & 0xFF);
}

// Where a meshlet's vertex begins in VertexData.
float* VertexOf(Meshlet meshlet, uint vertex)
{
    return VertexData + MeshletVertices[meshlet.firstVertex + vertex] * VertexFloats;
}

float3 ThreeAt(float* data)
{
    return float3(data[0], data[1], data[2]);
}

// A meshlet's own color: the golden ratio carries the hue far from those of the meshlets next to it.
float3 ColorOf(uint meshlet)
{
    float hue = frac(meshlet * 0.61803399f) * 6.0f;
    float3 pure = saturate(abs((float3(hue, hue, hue) + float3(0.0f, 4.0f, 2.0f)) % 6.0f - 3.0f) - 1.0f);
    return lerp(float3(1.0f, 1.0f, 1.0f), pure, 0.7f) * (meshlet % 2 == 0 ? 0.95f : 0.7f);
}

[shader("mesh")]
[outputtopology("triangle")]
[numthreads(MeshletVertexLimit, 1, 1)]
void Lit_MS(uint thread : SV_GroupThreadID, uint3 group : SV_GroupID, in payload MeshletPayload given,
    out vertices LIT_PIXEL vertices[MeshletVertexLimit], out indices uint3 triangles[MeshletTriangleLimit])
{
    Meshlet meshlet = Meshlets[given.meshlets[group.x]];
    SetMeshOutputCounts(meshlet.vertexCount, meshlet.triangleCount);
    if (thread < meshlet.vertexCount)
    {
        float* data = VertexOf(meshlet, thread);
        LIT_PIXEL vertex = LitOf(Instances[given.instance], given.instance, float4(ThreeAt(data), 1.0f),
            ThreeAt(data + NormalPlace), float4(ThreeAt(data + TangentPlace), data[TangentPlace + 3]),
            float2(data[TexturePlace], data[TexturePlace + 1]));
        if (ColorsMeshlets != 0)
        {
            vertex.albedo.rgb = ColorOf(given.meshlets[group.x]);
        }

        vertices[thread] = vertex;
    }

    for (uint triangle = thread; triangle < meshlet.triangleCount; triangle += MeshletVertexLimit)
    {
        triangles[triangle] = CornersOf(meshlet, triangle);
    }
}

// The vertices of Lit_MS, their places alone: for the depth.
[shader("mesh")]
[outputtopology("triangle")]
[numthreads(MeshletVertexLimit, 1, 1)]
void Depth_MS(uint thread : SV_GroupThreadID, uint3 group : SV_GroupID, in payload MeshletPayload given,
    out vertices DEPTH_PIXEL vertices[MeshletVertexLimit], out indices uint3 triangles[MeshletTriangleLimit])
{
    Meshlet meshlet = Meshlets[given.meshlets[group.x]];
    SetMeshOutputCounts(meshlet.vertexCount, meshlet.triangleCount);
    if (thread < meshlet.vertexCount)
    {
        vertices[thread].position =
            OnScreen(Instances[given.instance].Placed(float4(ThreeAt(VertexOf(meshlet, thread)), 1.0f)));
    }

    for (uint triangle = thread; triangle < meshlet.triangleCount; triangle += MeshletVertexLimit)
    {
        triangles[triangle] = CornersOf(meshlet, triangle);
    }
}
