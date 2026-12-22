// What the pictures are drawn with: corners from a buffer, colored or textured, and squares read by their address. An
// address on WebGPU is an offset in one storage buffer, as in the UI's Includes/TargetModel.fxh.

float4x4 World;
float4 Tint;

#ifdef ADAMANTIUM_WGSL
uint2 SquaresAddress;
[[vk::binding(0, 1)]] ByteAddressBuffer DeviceMemory;
#endif

struct Square
{
    float4 Place;
    float4 Color;
};

#ifdef ADAMANTIUM_WGSL
Square SquareAt(uint index) { return DeviceMemory.Load<Square>(SquaresAddress.x + index * sizeof(Square)); }
#else
Square* Squares;
Square SquareAt(uint index) { return Squares[index]; }
#endif

// Two bindings in WGSL, one in SPIR-V: what is declared after it is numbered otherwise in each.
Sampler2D<float4> Pair;
Texture2D<float4> Picture;
SamplerState PictureSampler;

struct VSInput
{
    float3 Position : POSITION;
    float2 At : TEXCOORD0;
};

struct PSInput
{
    float4 Position : SV_Position;
    float2 At : TEXCOORD0;
    float4 Color : COLOR0;
};

[shader("vertex")]
PSInput CornerVS(VSInput input)
{
    PSInput o;
    o.Position = mul(float4(input.Position, 1.0), World);
    o.At = input.At;
    o.Color = Tint;
    return o;
}

// WGSL counts the first instance in already, SPIR-V does not.
[shader("vertex")]
#ifdef ADAMANTIUM_WGSL
PSInput SquareVS(uint vertex : SV_VertexID, uint instance : SV_InstanceID)
{
    Square square = SquareAt(instance);
#else
PSInput SquareVS(uint vertex : SV_VertexID, uint instance : SV_InstanceID, uint first : SV_StartInstanceLocation)
{
    Square square = SquareAt(first + instance);
#endif
    float2 corner = float2(vertex & 1, vertex >> 1);
    PSInput o;
    o.Position = mul(float4(square.Place.xy + corner * square.Place.zw, 0.5, 1.0), World);
    o.At = corner;
    o.Color = square.Color * Tint;
    return o;
}

[shader("fragment")]
float4 ColorPS(PSInput input) : SV_Target
{
    return input.Color;
}

[shader("fragment")]
float4 PicturePS(PSInput input) : SV_Target
{
    return Picture.Sample(PictureSampler, input.At) * input.Color;
}

[shader("fragment")]
float4 PairPS(PSInput input) : SV_Target
{
    return Pair.Sample(input.At) * input.Color;
}

technique Scene
{
    pass Paired
    {
        VertexShader = CornerVS;
        PixelShader = PairPS;
    }

    pass DepthAlone
    {
        VertexShader = CornerVS;
    }

    pass Colored
    {
        VertexShader = CornerVS;
        PixelShader = ColorPS;
    }

    pass Textured
    {
        VertexShader = CornerVS;
        PixelShader = PicturePS;
    }

    pass ByAddress
    {
        VertexShader = SquareVS;
        PixelShader = ColorPS;
    }
}
