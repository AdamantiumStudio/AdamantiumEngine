// Fills with each corner's own color, its position given straight in clip space: a draw needing no parameters.
// Shader body is Slang.

struct VSInput { float2 Position : POSITION; float4 Color : COLOR; };
struct PSInput { float4 Position : SV_Position; float4 Color : COLOR; };

[shader("vertex")]
PSInput FillVS(VSInput input)
{
    PSInput o;
    o.Position = float4(input.Position, 0.0, 1.0);
    o.Color = input.Color;
    return o;
}

[shader("fragment")]
float4 FillPS(PSInput input) : SV_Target
{
    return input.Color;
}

technique ClipFill
{
    pass Run
    {
        VertexShader = FillVS;
        PixelShader = FillPS;
    }
}
