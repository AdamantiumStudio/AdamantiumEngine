// The PBR lighting model's passes: metalness, roughness and the maps, lit by every light of the clusters and by the
// scene's environment (Includes/PBRLighting.fxh). The clusters themselves are made by ForwardPlusEffect's AssignLights.

#include "Includes/MeshPixel.fxh"
#include "Includes/Shadows.fxh"
#include "Includes/ClusteredLights.fxh"
#include "Includes/PBRLighting.fxh"

[shader("fragment")]
float4 Opaque_PS(LIT_PIXEL input) : SV_TARGET
{
    return float4(PBRInFrame(LitPBR(input, BaseColorOf(input)).rgb), 1.0f);
}

[shader("fragment")]
float4 Masked_PS(LIT_PIXEL input) : SV_TARGET
{
    float4 base = BaseColorOf(input);
    clip(base.a - input.alphaCutoff);
    return float4(PBRInFrame(LitPBR(input, base).rgb), 1.0f);
}

[shader("fragment")]
WEIGHTED_PIXEL Weighted_PS(LIT_PIXEL input)
{
    float4 lit = LitPBR(input, BaseColorOf(input));
    return Weighted(PBRInFrame(lit.rgb), lit.a, input.viewPosition.z);
}

technique PBR
{
    pass Opaque
    {
        VertexShader = Lit_VS;
        PixelShader = Opaque_PS;
    }

    pass SkinnedOpaque
    {
        VertexShader = LitSkinned_VS;
        PixelShader = Opaque_PS;
    }

    pass Masked
    {
        VertexShader = Lit_VS;
        PixelShader = Masked_PS;
    }

    pass SkinnedMasked
    {
        VertexShader = LitSkinned_VS;
        PixelShader = Masked_PS;
    }

    pass Weighted
    {
        VertexShader = Lit_VS;
        PixelShader = Weighted_PS;
    }

    pass SkinnedWeighted
    {
        VertexShader = LitSkinned_VS;
        PixelShader = Weighted_PS;
    }
}
