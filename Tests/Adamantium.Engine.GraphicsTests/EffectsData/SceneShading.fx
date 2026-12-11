// A module's scene shading: a directional light tinted as the view's data says, and surfaces of one color that each
// copy's data says.

#define DIRECTIONAL_LIGHT_REACH(index, position, reach) Tinted(reach)
#include "Includes/ForwardPlus.fxh"

LightReach Tinted(LightReach reach)
{
    if ((uint64_t)SceneData != 0)
    {
        reach.radiance *= (*(float4*)SceneData).rgb;
    }

    return reach;
}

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
