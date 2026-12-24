// The lit passes of ForwardPlusEffect.fx, under the same names, with shadows; all else of the view is that effect's.
// FindShadows finds them by rays ahead: a pixel's shader that sends rays runs for every sample on an Apple card.

#include "Includes/MeshPixel.fxh"
#include "Includes/Meshlets.fxh"
#include "Includes/ClusteredLights.fxh"
#include "Includes/SimpleLighting.fxh"
#include "Includes/PBRLighting.fxh"
#include "Includes/Rays.fxh"
#include "Includes/TracedLighting.fxh"
#include "Includes/FoundShadows.fxh"

// A pixel as the lit passes shade it: the lights come to it as far as the rays sent ahead found.
struct SHADED_PIXEL
{
    LIT_PIXEL lit;

    FoundShadows PathOfLight()
    {
        return FoundShadows::At(lit);
    }
};

#include "Includes/LitPasses.fxh"

// The see-through layers send rays themselves, as none from the eye tells which of them a pixel is of: one to each
// light that casts shadows, whatever its size, as the layers may be many.
struct SharpShadows : ILightPath
{
    // Where the rays start.
    float3 position;
    // Square to the surface, to the side seen.
    float3 outward;

    float3 LetThrough(float3 given, ClusterLight light, LightReach reach, float3 inView)
    {
        // A pixel shaded only for its neighbors' derivatives sends none: a Metal card has hung on those.
        if (IsHelperLane() || light.shadowNumber == 0 || MostOf(given) <= 0.0f)
        {
            return given;
        }

        float3 toLight = mul(float4(reach.toLight, 0.0f), WorldFromView).xyz;
        return given * ShareAlong(RayToLight(light, position, inView, toLight, 0.0f), outward);
    }
};

// A pixel of a see-through layer, with what RoundedPlace is reckoned by there: the sum over the corners, each of normal
// N, of dot(corner, N) * N less N * dot(N, P), worked out at the corners and shared across.
struct SEE_THROUGH_PIXEL
{
    LIT_PIXEL lit;
    float3 planes : TEXCOORD5;
    // The products of the normal's parts: xx, yy, zz, then xy, yz, zx.
    float3 squares : TEXCOORD6;
    float3 products : TEXCOORD7;

    float3 RiseOver(float3 outward)
    {
        float3 at = lit.viewPosition;
        float3 rise = planes - squares * at
            - float3(products.x * at.y + products.z * at.z, products.x * at.x + products.y * at.z,
                products.y * at.y + products.z * at.x);
        // Under a hollow surface: the triangle itself is nearer.
        return dot(rise, outward) > 0.0f ? rise : 0.0f;
    }

    SharpShadows PathOfLight()
    {
        float3 toEye = ToEyeFrom(lit.viewPosition);
        float3 across = cross(ddx(lit.viewPosition), ddy(lit.viewPosition));
        // Made short first: a near triangle's square does not fit a float.
        across /= max(MostOf(abs(across)), 1e-37f);
        float3 outward = SeenNormal(across, toEye, across);
        float3 risen = mul(float4(lit.viewPosition + RiseOver(outward), 0.0f), WorldFromView).xyz;
        SharpShadows path;
        path.outward = mul(float4(outward, 0.0f), WorldFromView).xyz;
        path.position = risen + path.outward * LeaveOf(risen, Instances[lit.instance].world[3].xyz);
        return path;
    }
};

#include "Includes/SeeThroughPasses.fxh"

SEE_THROUGH_PIXEL SeeThroughOf(LIT_PIXEL lit)
{
    // As the rasterizer weighs the corners, not as long as the copy is scaled.
    float3 n = dot(lit.viewNormal, lit.viewNormal) > 1e-8f ? normalize(lit.viewNormal) : 0.0f;
    SEE_THROUGH_PIXEL output;
    output.lit = lit;
    output.planes = dot(lit.viewPosition, n) * n;
    output.squares = n * n;
    output.products = n * n.yzx;
    return output;
}

[shader("vertex")]
SEE_THROUGH_PIXEL SeeThrough_VS(MESH_VERTEX input, uint instanceId : SV_InstanceID)
{
    return SeeThroughOf(LitVertexOf(input, instanceId));
}

[shader("vertex")]
SEE_THROUGH_PIXEL SeeThroughSkinned_VS(SKINNED_VERTEX input, uint instanceId : SV_InstanceID)
{
    return SeeThroughOf(LitVertexOf(input, instanceId));
}

[shader("mesh")]
[outputtopology("triangle")]
[numthreads(MeshletVertexLimit, 1, 1)]
void SeeThrough_MS(uint thread : SV_GroupThreadID, uint3 group : SV_GroupID, in payload MeshletPayload given,
    out vertices SEE_THROUGH_PIXEL vertices[MeshletVertexLimit], out indices uint3 triangles[MeshletTriangleLimit])
{
    Meshlet meshlet = Meshlets[given.meshlets[group.x]];
    SetMeshOutputCounts(meshlet.vertexCount, meshlet.triangleCount);
    if (thread < meshlet.vertexCount)
    {
        vertices[thread] = SeeThroughOf(LitVertexOf(meshlet, given, group.x, thread));
    }

    for (uint triangle = thread; triangle < meshlet.triangleCount; triangle += MeshletVertexLimit)
    {
        triangles[triangle] = CornersOf(meshlet, triangle);
    }
}

technique Shadows
{
    pass Find
    {
        ComputeShader = FindShadows_CS;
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
        VertexShader = SeeThrough_VS;
        PixelShader = LitWeightedColored_PS;
    }

    pass WeightedTextured
    {
        VertexShader = SeeThrough_VS;
        PixelShader = LitWeightedTextured_PS;
    }

    pass SkinnedWeightedColored
    {
        VertexShader = SeeThroughSkinned_VS;
        PixelShader = LitWeightedColored_PS;
    }

    pass SkinnedWeightedTextured
    {
        VertexShader = SeeThroughSkinned_VS;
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
        MeshShader = SeeThrough_MS;
        PixelShader = LitWeightedColored_PS;
    }

    pass MeshletWeightedTextured
    {
        TaskShader = Meshlets_TS;
        MeshShader = SeeThrough_MS;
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
        VertexShader = SeeThrough_VS;
        PixelShader = PBRWeighted_PS;
    }

    pass SkinnedWeighted
    {
        VertexShader = SeeThroughSkinned_VS;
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
        MeshShader = SeeThrough_MS;
        PixelShader = PBRWeighted_PS;
    }
}
