// How far the copies of meshes that move by themselves went on the screen since the last frame, over the scene's depth.

#include "ScreenMotion.fxh"

// Where the copies were in the last frame, from its eye, in the order of Instances.
float4x4* PreviousWorlds;
// How each went: 1 moved by itself or is drawn for the last time, 0.5 stands but did not in the last frame, 0 stands,
// -1 was not there. Another effect may mark what changed its look with how much of the frame it takes, below nought.
float* Moves;
// How the last frame and this one saw them, with no shift of a part of a pixel.
float4x4 PreviousViewProjection;
float4x4 SteadyViewProjection;

// How much nearer than its own depth a copy is drawn: it is then seen wherever the scene shows it.
static const float MotionTowardEye = 1.0005f;

struct MOVED_PIXEL
{
    float4 position : SV_POSITION;
    float4 now : TEXCOORD0;
    float4 before : TEXCOORD1;
    nointerpolation float move : TEXCOORD2;
};

MOVED_PIXEL MovedOf(uint at, float4 position)
{
    MOVED_PIXEL output;
    float4 placed = Instances[at].Placed(position);
    output.position = OnScreen(placed);
    output.position.z *= MotionTowardEye;
    output.now = mul(placed, SteadyViewProjection);
    output.before = mul(mul(position, PreviousWorlds[at]), PreviousViewProjection);
    output.move = Moves[at];
    return output;
}

[shader("vertex")]
MOVED_PIXEL Moved_VS(MESH_VERTEX input, uint instanceId : SV_InstanceID)
{
    return MovedOf(InstanceBase + instanceId, float4(input.position.xyz, 1.0f));
}

// Its joints as they are now: only the whole of it is taken to have moved.
[shader("vertex")]
MOVED_PIXEL MovedSkinned_VS(SKINNED_VERTEX input, uint instanceId : SV_InstanceID)
{
    MeshInstance instance = InstanceOf(instanceId);
    float4x4 skin = SkinOf(Palettes + instance.slots.x, instance.slots.y, input.jointIndices, input.jointWeights);
    return MovedOf(InstanceBase + instanceId, mul(float4(input.position.xyz, 1.0f), skin));
}

// The last number is how a whole thing went; what only sways, such as leaves, has none.
[shader("fragment")]
float4 Moved_PS(MOVED_PIXEL input) : SV_TARGET
{
    return float4(MotionBetween(input.now, input.before).xyz, input.move);
}
