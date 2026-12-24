// The shadows of a view found by rays ahead of its lit passes: how much of each light comes to the surface seen through
// the middle of each pixel, and what the lit passes read of that. Included after TracedLighting.fxh.

// For each pixel of the view, a row after another: how far the surface is, as EvenDepth tells it, NoSurface where there
// is none; then the shares of the lights that cast shadows by their numbers, a byte each, four to a uint.
uint* Shadows;
uint2 ShadowSize;
// How many uints a pixel has.
uint ShadowStride;

// As many lights of a view as cast shadows in it at once, drawn by the lit passes.
static const uint MostShadows = 32;
static const uint SharesInUint = 4;
static const uint AllShares = 0xFFFFFFFFu;
static const float NoSurface = 1e30f;

uint* ShadowsAt(uint2 pixel)
{
    return Shadows + (pixel.y * ShadowSize.x + pixel.x) * ShadowStride;
}

// A number for a depth in view space that a flat surface changes evenly across the view. Not the depth on the target:
// in a flat view that is too coarse to tell two sides of an edge apart.
float EvenDepth(float depth)
{
    return ClusterW.x != 0.0f ? 1.0f / (depth * ClusterW.x + ClusterW.y) : depth;
}

// What the eye meets first along a ray that hides what is behind it; false where it is nothing.
bool FindSolid(RayDesc ray, out RayHit hit)
{
    hit = (RayHit)0;
    for (uint i = 0; i < MostSurfaces; i++)
    {
        if (!FindNearest(ray, hit))
        {
            return false;
        }

        if (RayMeshes[hit.instance].isSeeThrough == 0 && !IsCulled(hit, ray.Direction))
        {
            return true;
        }

        PassThrough(ray, hit);
    }

    return false;
}

[shader("compute")]
[numthreads(8, 8, 1)]
void FindShadows_CS(uint3 id : SV_DispatchThreadID)
{
    if (any(id.xy >= ShadowSize))
    {
        return;
    }

    uint shares[MostShadows / SharesInUint];
    for (uint i = 0; i < MostShadows / SharesInUint; i++)
    {
        shares[i] = AllShares;
    }

    float2 pixel = ViewportRect.xy + id.xy + 0.5f;
    RayDesc ray = RayThrough(pixel);
    RayHit hit;
    float depth = NoSurface;
    if (FindSolid(ray, hit))
    {
        depth = EvenDepth(mul(float4(hit.position, 1.0f), view).z);
        float3 outward = dot(hit.across, ray.Direction) > 0.0f ? -hit.across : hit.across;
        float3 position = RoundedPlace(hit, outward) + outward * LeaveOf(hit);
        float3 inView = mul(float4(position, 1.0f), view).xyz;
        float turn = Interleaved(pixel);
        uint cluster = ClusterAt(pixel, inView.z);
        uint count = LightsOf(cluster);
        for (uint i = 0; i < count; i++)
        {
            ClusterLight light = LightOf(cluster, i);
            LightReach reach = light.ReachAt(inView);
            if (light.shadowNumber == 0 || MostOf(reach.radiance) <= 0.0f)
            {
                continue;
            }

            float3 toLight = mul(float4(reach.toLight, 0.0f), WorldFromView).xyz;
            uint missing = 255 - (uint)(ShareOf(light, position, outward, inView, toLight, turn) * 255.0f + 0.5f);
            uint place = light.shadowNumber - 1;
            shares[place / SharesInUint] -= missing << (place % SharesInUint * 8);
        }
    }

    uint* found = ShadowsAt(id.xy);
    found[0] = asuint(depth);
    for (uint i = 1; i < ShadowStride; i++)
    {
        found[i] = shares[i - 1];
    }
}

// The lights that cast shadows come to a pixel as far as the rays found.
struct FoundShadows : ILightPath
{
    uint* found;

    float3 LetThrough(float3 given, ClusterLight light, LightReach reach, float3 position)
    {
        if (light.shadowNumber == 0)
        {
            return given;
        }

        uint place = light.shadowNumber - 1;
        uint share = found[1 + place / SharesInUint] >> (place % SharesInUint * 8) & 0xFF;
        return given * (share / 255.0f);
    }

    // What was found for the surface drawn at a pixel. At an edge it may be another than the one seen through the
    // pixel's middle, and then its shares are a neighbor's: told by the depth, which a flat surface changes evenly.
    static FoundShadows At(LIT_PIXEL lit)
    {
        int2 pixel = int2(lit.position.xy - ViewportRect.xy);
        float depth = EvenDepth(lit.viewPosition.z);
        float2 slope = float2(ddx(depth), ddy(depth));
        FoundShadows path;
        path.found = ShadowsAt(clamp(pixel, 0, int2(ShadowSize) - 1));
        float apart = abs(asfloat(path.found[0]) - depth);
        // The same but for rounding, of a triangle's corners to parts of a pixel too.
        if (apart <= 1e-5f * abs(depth) + 0.01f * (abs(slope.x) + abs(slope.y)))
        {
            return path;
        }

        for (int i = 0; i < 9; i++)
        {
            int2 aside = int2(i % 3, i / 3) - 1;
            int2 beside = pixel + aside;
            if (any(beside < 0) || any(beside >= int2(ShadowSize)))
            {
                continue;
            }

            uint* there = ShadowsAt(beside);
            float away = abs(asfloat(there[0]) - depth - dot(slope, float2(aside)));
            if (away < apart)
            {
                apart = away;
                path.found = there;
            }
        }

        return path;
    }
};
