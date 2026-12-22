// The depth set inside a rectangle by drawing over it, for a graphics API that clears whole targets alone. The depth
// written is the viewport's: its nearest and farthest are one number.

// One triangle over the whole viewport, twice its size.
[shader("vertex")]
float4 DepthClear_VS(uint vertexId : SV_VertexID) : SV_POSITION
{
    return float4(float2((vertexId << 1) & 2, vertexId & 2) * 2.0f - 1.0f, 0.0f, 1.0f);
}

[shader("fragment")]
void DepthClear_PS()
{
}

technique DepthClear
{
    pass Draw
    {
        VertexShader = DepthClear_VS;
        PixelShader = DepthClear_PS;
    }
}
