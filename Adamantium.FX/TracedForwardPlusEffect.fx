// The lit passes of ForwardPlusEffect.fx, under the same names, with shadows and reflections; all else of the view is
// that effect's. FindLight finds both by rays ahead: a pixel's shader that sends rays runs for every sample on an Apple
// card.

#include "Includes/MeshPixel.fxh"
#include "Includes/Meshlets.fxh"
#include "Includes/ClusteredLights.fxh"
#include "Includes/SimpleLighting.fxh"
#include "Includes/PBRLighting.fxh"
#include "Includes/Rays.fxh"
#include "Includes/TracedLighting.fxh"
#include "Includes/MirroredLight.fxh"
#include "Includes/FoundLight.fxh"

// A pixel as the lit passes shade it: light comes to it as the rays sent ahead found.
struct SHADED_PIXEL
{
    LIT_PIXEL lit;

    FoundLight PathOfLight()
    {
        return FoundLight::At(lit, 0, 0);
    }
};

struct SEE_THROUGH_PIXEL
{
    LIT_PIXEL lit;

    FoundLight PathOfLight()
    {
        return FoundLight::At(lit, 1, SeeThroughLayers);
    }
};

#include "Includes/LitPasses.fxh"
#include "Includes/SeeThroughPasses.fxh"

technique Rays
{
    pass FindLight
    {
        ComputeShader = FindLight_CS;
    }
}

technique ForwardPlus
{
    pass Colored
    {
        VertexShader = Lit_VS;
        PixelShader = LitColored_PS;
    }

    pass Textured
    {
        VertexShader = Lit_VS;
        PixelShader = LitTextured_PS;
    }

    pass SkinnedColored
    {
        VertexShader = LitSkinned_VS;
        PixelShader = LitColored_PS;
    }

    pass SkinnedTextured
    {
        VertexShader = LitSkinned_VS;
        PixelShader = LitTextured_PS;
    }

    pass MaskedTextured
    {
        VertexShader = Lit_VS;
        PixelShader = LitMaskedTextured_PS;
    }

    pass SkinnedMaskedTextured
    {
        VertexShader = LitSkinned_VS;
        PixelShader = LitMaskedTextured_PS;
    }

    pass WeightedColored
    {
        VertexShader = Lit_VS;
        PixelShader = LitWeightedColored_PS;
    }

    pass WeightedTextured
    {
        VertexShader = Lit_VS;
        PixelShader = LitWeightedTextured_PS;
    }

    pass SkinnedWeightedColored
    {
        VertexShader = LitSkinned_VS;
        PixelShader = LitWeightedColored_PS;
    }

    pass SkinnedWeightedTextured
    {
        VertexShader = LitSkinned_VS;
        PixelShader = LitWeightedTextured_PS;
    }

    pass MeshletColored
    {
        TaskShader = Meshlets_TS;
        MeshShader = Lit_MS;
        PixelShader = LitColored_PS;
    }

    pass MeshletTextured
    {
        TaskShader = Meshlets_TS;
        MeshShader = Lit_MS;
        PixelShader = LitTextured_PS;
    }

    pass MeshletMaskedTextured
    {
        TaskShader = Meshlets_TS;
        MeshShader = Lit_MS;
        PixelShader = LitMaskedTextured_PS;
    }

    pass MeshletWeightedColored
    {
        TaskShader = Meshlets_TS;
        MeshShader = Lit_MS;
        PixelShader = LitWeightedColored_PS;
    }

    pass MeshletWeightedTextured
    {
        TaskShader = Meshlets_TS;
        MeshShader = Lit_MS;
        PixelShader = LitWeightedTextured_PS;
    }
}

// A PBR pass reads a texture when it has one, so one pass serves a surface with or without.
technique PBR
{
    pass Opaque
    {
        VertexShader = Lit_VS;
        PixelShader = PBROpaque_PS;
    }

    pass SkinnedOpaque
    {
        VertexShader = LitSkinned_VS;
        PixelShader = PBROpaque_PS;
    }

    pass Masked
    {
        VertexShader = Lit_VS;
        PixelShader = PBRMasked_PS;
    }

    pass SkinnedMasked
    {
        VertexShader = LitSkinned_VS;
        PixelShader = PBRMasked_PS;
    }

    pass Weighted
    {
        VertexShader = Lit_VS;
        PixelShader = PBRWeighted_PS;
    }

    pass SkinnedWeighted
    {
        VertexShader = LitSkinned_VS;
        PixelShader = PBRWeighted_PS;
    }

    pass MeshletOpaque
    {
        TaskShader = Meshlets_TS;
        MeshShader = Lit_MS;
        PixelShader = PBROpaque_PS;
    }

    pass MeshletMasked
    {
        TaskShader = Meshlets_TS;
        MeshShader = Lit_MS;
        PixelShader = PBRMasked_PS;
    }

    pass MeshletWeighted
    {
        TaskShader = Meshlets_TS;
        MeshShader = Lit_MS;
        PixelShader = PBRWeighted_PS;
    }
}
