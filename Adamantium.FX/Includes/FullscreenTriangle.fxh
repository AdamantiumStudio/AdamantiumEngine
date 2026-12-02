// One triangle over the whole target, for the passes that draw a picture rather than meshes.

struct FULLSCREEN_PIXEL
{
    float4 position : SV_POSITION;
    // Where the pixel lies in clip space, -1 to 1 across and down.
    float2 clip : TEXCOORD0;
};

[shader("vertex")]
FULLSCREEN_PIXEL Fullscreen_VS(uint vertexId : SV_VertexID)
{
    float2 corner = float2((vertexId << 1) & 2, vertexId & 2) * 2.0f - 1.0f;
    FULLSCREEN_PIXEL output;
    output.position = float4(corner, 0.0f, 1.0f);
    output.clip = corner;
    return output;
}
