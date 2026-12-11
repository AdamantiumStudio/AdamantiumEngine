// A module's scene shading: a sun's red let through and little of its green and blue, and surfaces of one color that
// each copy's data says.

#define SUNLIGHT_SHARE(position, toLight) float3(1.0f, 0.2f, 0.2f)
#include "Includes/ForwardPlus.fxh"

[shader("fragment")]
float4 Plain_PS(LIT_PIXEL input) : SV_TARGET
{
    return *(float4*)Instances[input.instance].data;
}

technique Plain
{
    pass Opaque
    {
        VertexShader = Lit_VS;
        PixelShader = Plain_PS;
    }
}
