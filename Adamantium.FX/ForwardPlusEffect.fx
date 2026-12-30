// Clustered forward shading. AssignLights lists, per cluster, the point and spot lights that reach it; the lit passes
// shade a pixel with its own cluster's list - the ForwardPlus technique by the simple lighting model
// (Includes/SimpleLighting.fxh), the PBR technique by the PBR one (Includes/PBRLighting.fxh). The see-through layers'
// composite serves both. FindLight goes ahead of the lit passes of a view with shadows or reflections and finds them by
// rays, where the card traces them; the lit passes send none. The six passes after it blur what rough surfaces mirror.

#include "Includes/MeshPixel.fxh"
#include "Includes/Meshlets.fxh"
#include "Includes/ClusteredLights.fxh"
#include "Includes/ShadowCaster.fxh"
#include "Includes/OwnMotion.fxh"
#include "Includes/SimpleLighting.fxh"
#include "Includes/PBRLighting.fxh"
#include "Includes/Rays.fxh"
#include "Includes/TracedLighting.fxh"
#include "Includes/PixelPacking.fxh"
#include "Includes/MirroredLight.fxh"
#include "Includes/BlurredMirrors.fxh"
#include "Includes/TracedLight.fxh"
#include "Includes/FullscreenTriangle.fxh"

// The see-through layers' textures in meshTextures, resolved: the weighted sums and the coverage.
uint AccumulatedTexture;
uint CoverageTexture;

// How deep the last slice goes: what lies past the clusters' far reads its list, so it reaches all there is to see.
static const float PastTheLastSlice = 1e18f;

float SliceDepth(uint slice)
{
    return exp(slice / ClusterDepth.z + ClusterDepth.w);
}

[shader("compute")]
[numthreads(64, 1, 1)]
void AssignLightsCS(uint3 tid : SV_DispatchThreadID)
{
    uint cluster = tid.x;
    if (cluster >= ClusterCount)
    {
        return;
    }

    uint x = cluster % ClusterX;
    uint y = (cluster / ClusterX) % ClusterY;
    uint z = cluster / (ClusterX * ClusterY);

    // A flat view also sees behind the camera: its first slice reaches back as far as the last reaches ahead.
    float zNear = z == 0 && ClusterW.y > 0.0f ? -ClusterDepth.y : SliceDepth(z);
    float zFar = z == ClusterZ - 1 ? PastTheLastSlice : SliceDepth(z + 1);
    float wNear = zNear * ClusterW.x + ClusterW.y;
    float wFar = zFar * ClusterW.x + ClusterW.y;
    float2 a = (float2(x, y) / float2(ClusterX, ClusterY) * 2.0f - 1.0f) * InverseScale;
    float2 b = (float2(x + 1, y + 1) / float2(ClusterX, ClusterY) * 2.0f - 1.0f) * InverseScale;
    float3 boxMin = float3(min(min(a * wNear, a * wFar), min(b * wNear, b * wFar)), zNear);
    float3 boxMax = float3(max(max(a * wNear, a * wFar), max(b * wNear, b * wFar)), zFar);

    uint first = cluster * MaxLightsPerCluster;
    uint count = 0;
    for (uint i = DirectionalCount; i < LightCount; i++)
    {
        float4 sphere = Lights[i].positionRange;
        float3 gap = clamp(sphere.xyz, boxMin, boxMax) - sphere.xyz;
        if (dot(gap, gap) <= sphere.w * sphere.w && count < MaxLightsPerCluster)
        {
            ClusterLights[first + count] = i;
            count++;
        }
    }

    ClusterCounts[cluster] = count;
}

// The depth alone: no color. Empty and not left out: KosmicKrisp, the Vulkan driver on macOS, crashes compiling this
// pass with its vertex shader alone.
[shader("fragment")]
void Depth_PS()
{
}

[shader("fragment")]
float4 Shadow_PS(DEPTH_PIXEL input) : SV_TARGET
{
    return ShadowOf(input.position.z);
}

// A masked surface casts its shadow with its holes in it.
[shader("fragment")]
float4 ShadowMasked_PS(LIT_PIXEL input) : SV_TARGET
{
    float4 shadow = ShadowOf(input.position.z);
    clip(BaseColorOf(input).a - input.alphaCutoff);
    return shadow;
}

[shader("fragment")]
float4 LitColored_PS(LIT_PIXEL input) : SV_TARGET
{
    float3 lit = Shade(Linear(input.albedo.rgb), input.viewPosition, input.viewNormal, input.position.xy,
        TracedLight::At(input, 0, 0));
    return float4(lit + EmissionOf(input), 1.0f);
}

[shader("fragment")]
float4 LitTextured_PS(LIT_PIXEL input) : SV_TARGET
{
    float4 surface = SurfaceOf(input);
    float3 lit = Shade(surface.rgb, input.viewPosition, input.viewNormal, input.position.xy,
        TracedLight::At(input, 0, 0));
    return float4(lit + EmissionOf(input), 1.0f);
}

[shader("fragment")]
float4 LitMaskedTextured_PS(LIT_PIXEL input) : SV_TARGET
{
    // Lit before the cut: the lighting takes derivatives, which a pixel left out of its quad would make undefined.
    float4 surface = SurfaceOf(input);
    float3 lit = Shade(surface.rgb, input.viewPosition, input.viewNormal, input.position.xy,
        TracedLight::At(input, 0, 0));
    CutOut(input, surface.a);
    return float4(lit + EmissionOf(input), 1.0f);
}

[shader("fragment")]
WEIGHTED_PIXEL LitWeightedColored_PS(LIT_PIXEL input)
{
    float3 lit = Shade(Linear(input.albedo.rgb), input.viewPosition, input.viewNormal, input.position.xy,
        TracedLight::At(input, 1, SeeThroughLayers));
    return Weighted(lit + EmissionOf(input), input.albedo.a, input.viewPosition.z);
}

[shader("fragment")]
WEIGHTED_PIXEL LitWeightedTextured_PS(LIT_PIXEL input)
{
    float4 surface = SurfaceOf(input);
    float3 lit = Shade(surface.rgb, input.viewPosition, input.viewNormal, input.position.xy,
        TracedLight::At(input, 1, SeeThroughLayers));
    return Weighted(lit + EmissionOf(input), surface.a * input.albedo.a, input.viewPosition.z);
}

[shader("fragment")]
float4 PBROpaque_PS(LIT_PIXEL input) : SV_TARGET
{
    return float4(ToTargetColorSpace(LitPBR(input, BaseColorOf(input), TracedLight::At(input, 0, 0)).rgb), 1.0f);
}

[shader("fragment")]
float4 PBRMasked_PS(LIT_PIXEL input) : SV_TARGET
{
    // Lit before the cut: the lighting takes derivatives, which a pixel left out of its quad would make undefined.
    float4 base = BaseColorOf(input);
    float3 lit = LitPBR(input, base, TracedLight::At(input, 0, 0)).rgb;
    clip(base.a - input.alphaCutoff);
    return float4(ToTargetColorSpace(lit), 1.0f);
}

[shader("fragment")]
WEIGHTED_PIXEL PBRWeighted_PS(LIT_PIXEL input)
{
    float4 lit = LitPBR(input, BaseColorOf(input), TracedLight::At(input, 1, SeeThroughLayers));
    return Weighted(ToTargetColorSpace(lit.rgb), lit.a, input.viewPosition.z);
}

// The see-through layers' average color, weighted, laid over the scene as much as they cover it.
[shader("fragment")]
float4 WeightedComposite_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    int3 pixel = int3(input.position.xy, 0);
    float coverage = meshTextures[NonUniformResourceIndex(CoverageTexture)].Load(pixel).r;
    if (coverage <= 0.0f)
    {
        discard;
    }

    float4 accumulated = meshTextures[NonUniformResourceIndex(AccumulatedTexture)].Load(pixel);
    return float4(accumulated.rgb / max(accumulated.a, 1e-5f), saturate(coverage));
}

technique ForwardPlus
{
    pass AssignLights
    {
        ComputeShader = AssignLightsCS;
    }

    pass FindLight
    {
        ComputeShader = FindLight_CS;
    }

    pass SendMirroredRays
    {
        ComputeShader = SendMirroredRays_CS;
    }

    pass MeanNear
    {
        ComputeShader = MeanNear_CS;
    }

    pass MeanWide
    {
        ComputeShader = MeanWide_CS;
    }

    pass SpreadMirrors
    {
        ComputeShader = SpreadMirrors_CS;
    }

    pass EvenMirrors
    {
        ComputeShader = EvenMirrors_CS;
    }

    pass SmoothMirrors
    {
        ComputeShader = SmoothMirrors_CS;
    }

    pass Depth
    {
        VertexShader = Depth_VS;
        PixelShader = Depth_PS;
    }

    pass SkinnedDepth
    {
        VertexShader = DepthSkinned_VS;
        PixelShader = Depth_PS;
    }

    pass Moved
    {
        VertexShader = Moved_VS;
        PixelShader = Moved_PS;
    }

    pass SkinnedMoved
    {
        VertexShader = MovedSkinned_VS;
        PixelShader = Moved_PS;
    }

    pass Shadow
    {
        VertexShader = Depth_VS;
        PixelShader = Shadow_PS;
    }

    pass SkinnedShadow
    {
        VertexShader = DepthSkinned_VS;
        PixelShader = Shadow_PS;
    }

    pass MaskedShadow
    {
        VertexShader = Lit_VS;
        PixelShader = ShadowMasked_PS;
    }

    pass SkinnedMaskedShadow
    {
        VertexShader = LitSkinned_VS;
        PixelShader = ShadowMasked_PS;
    }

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

    // As the passes without Meshlet in their names, drawn by meshlets.
    pass MeshletDepth
    {
        TaskShader = Meshlets_TS;
        MeshShader = Depth_MS;
        PixelShader = Depth_PS;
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

    // Counts the meshlets the passes above draw, and draws nothing itself.
    pass CountMeshlets
    {
        TaskShader = CountMeshlets_TS;
        MeshShader = Depth_MS;
        PixelShader = Depth_PS;
    }

    pass WeightedComposite
    {
        VertexShader = Fullscreen_VS;
        PixelShader = WeightedComposite_PS;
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
