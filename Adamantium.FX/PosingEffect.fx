// The vertices of a skinned mesh where its joints carry them, written out as those of a mesh drawn unbent: for what
// reads a mesh from memory and not as it is drawn, as rays do.

#include "Includes/Normals.fxh"
#include "Includes/Skinning.fxh"
#include "Includes/MeshVertices.fxh"

// A SkinnedMeshVertex: a MeshVertex, then its joints and their weights.
static const uint SkinnedVertexFloats = VertexFloats + 8;
static const uint JointPlace = VertexFloats;
static const uint WeightPlace = VertexFloats + 4;
static const uint BitangentPlace = TangentPlace + 4;

float* Skinned;
float* Posed;
// Where each vertex stood in the previous pose, a place alone; written ahead of the new pose.
float* PreviousVertices;
// 0 when there was none: then as in the new one.
uint HasPreviousPose;
uint VertexCount;
float4x4* Joints;
uint JointCount;

void Write(float* data, float3 value)
{
    data[0] = value.x;
    data[1] = value.y;
    data[2] = value.z;
}

// As LitSkinned_VS bends a vertex it draws.
[shader("compute")]
[numthreads(64, 1, 1)]
void Vertices_CS(uint3 id : SV_DispatchThreadID)
{
    if (id.x >= VertexCount)
    {
        return;
    }

    float* from = Skinned + id.x * SkinnedVertexFloats;
    float* to = Posed + id.x * VertexFloats;
    float* previous = PreviousVertices + id.x * 3;
    float4x4 skin = SkinOf(Joints, JointCount, FourAt(from + JointPlace), FourAt(from + WeightPlace));
    float3 posed = mul(float4(ThreeAt(from), 1.0f), skin).xyz;
    Write(previous, HasPreviousPose != 0 ? ThreeAt(to) : posed);
    for (uint place = 0; place < VertexFloats; place++)
    {
        to[place] = from[place];
    }

    Write(to, posed);
    Write(to + NormalPlace, TurnNormal(ThreeAt(from + NormalPlace), (float3x3)skin));
    Write(to + TangentPlace, mul(ThreeAt(from + TangentPlace), (float3x3)skin));
    Write(to + BitangentPlace, mul(ThreeAt(from + BitangentPlace), (float3x3)skin));
}

technique Posing
{
    pass Vertices
    {
        ComputeShader = Vertices_CS;
    }
}
