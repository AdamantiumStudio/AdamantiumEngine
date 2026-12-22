// A picture drawn scaled over a target, for a graphics API that has no copy that scales.

Texture2D Source;
SamplerState SourceSampler;

// The part of the source taken: its corner (.xy) and its size (.zw), of 0 to 1.
float4 Part;

// Where that part lies in clip space: its corner (.xy) and its size (.zw).
float4 Place;

struct BLIT_PIXEL
{
    float4 position : SV_POSITION;
    float2 uv : TEXCOORD0;
};

// One triangle over the whole target, twice its size.
[shader("vertex")]
BLIT_PIXEL Blit_VS(uint vertexId : SV_VertexID)
{
    float2 corner = float2((vertexId << 1) & 2, vertexId & 2);
    BLIT_PIXEL output;
    output.position = float4(Place.xy + corner * Place.zw, 0.0f, 1.0f);
    output.uv = Part.xy + corner * Part.zw;
    return output;
}

[shader("fragment")]
float4 Blit_PS(BLIT_PIXEL input) : SV_TARGET
{
    return Source.SampleLevel(SourceSampler, input.uv, 0.0f);
}

technique Blit
{
    pass Draw
    {
        VertexShader = Blit_VS;
        PixelShader = Blit_PS;
    }
}
