// The light of a view found by rays ahead of its lit passes: how much of each light comes to the surface seen through
// the middle of each pixel, and to the see-through ones before it, and what each mirrors; and how the lit passes read
// that. Included after BlurredMirrors.fxh.

// For each pixel of the view, a row after another: how far the surface is, as EvenDepth tells it, NoSurface where there
// is none; the shares of the lights that cast shadows by their numbers, a byte each, four to a uint; and last, in a
// view that has mirrors, what it mirrors, packed, NoImage where no ray was sent for that or it is only to be seen
// blurred. After those of the surfaces that hide what is behind them, those of the see-through ones nearest to the eye,
// a layer after another.
// Null for a surface that has none found for it.
uint* Found;
uint2 FoundSize;
// How many uints a pixel has in a layer.
uint FoundStride;
// How many see-through layers are stored; what is behind them goes by the one nearest to it.
uint SeeThroughLayers;

static const uint SharesInUint = 4;
static const uint AllShares = 0xFFFFFFFFu;

uint* FoundAt(uint2 pixel, uint layer)
{
    return Found + ((layer * FoundSize.y + pixel.y) * FoundSize.x + pixel.x) * FoundStride;
}

// How many uints of a pixel are shares.
uint ShareCount()
{
    return FoundStride - (RoughestMirror > 0.0f ? 2 : 1);
}

// Whether shares are stored of a light: not of one that casts no shadows, nor of one that casts them in mirrors alone.
bool HasShares(ClusterLight light)
{
    return light.shadowNumber != 0 && light.shadowNumber <= MostShadows;
}

// Keeps what comes to the surface met and what it mirrors. turn: how far the shadow rays of the pixel are turned.
void Keep(uint2 id, uint layer, RayDesc ray, RayHit hit, float turn)
{
    uint shares[MostShadows / SharesInUint];
    for (uint i = 0; i < MostShadows / SharesInUint; i++)
    {
        shares[i] = AllShares;
    }

    float3 outward = dot(hit.across, ray.Direction) > 0.0f ? -hit.across : hit.across;
    float3 position = RoundedPlace(hit, outward) + outward * LeaveOf(hit);
    float3 inView = mul(float4(position, 1.0f), view).xyz;
    uint cluster = ClusterAt(ViewportRect.xy + id + 0.5f, inView.z);
    uint count = LightsOf(cluster);
    for (uint i = 0; i < count; i++)
    {
        ClusterLight light = LightOf(cluster, i);
        LightReach reach = light.ReachAt(inView);
        if (!HasShares(light) || MostOf(reach.radiance) <= 0.0f)
        {
            continue;
        }

        float3 toLight = mul(float4(reach.toLight, 0.0f), WorldFromView).xyz;
        uint missing = 255 - (uint)(ShareOf(light, position, outward, inView, toLight, turn) * 255.0f + 0.5f);
        uint place = light.shadowNumber - 1;
        shares[place / SharesInUint] -= missing << (place % SharesInUint * 8);
    }

    uint* found = FoundAt(id, layer);
    found[0] = asuint(EvenDepth(mul(float4(hit.position, 1.0f), view).z));
    for (uint i = 0; i < ShareCount(); i++)
    {
        found[1 + i] = shares[i];
    }

    if (RoughestMirror <= 0.0f || RayMeshes[hit.instance].isPhysical == 0)
    {
        return;
    }

    TracedSurface surface = SurfaceAt(hit, ray.Direction, 0.0f, PixelAcross(inView.z));
    bool isSolid = layer == 0;
    if ((isSolid ? ShareOfRays(surface.rough) : ShareOfClearRays(surface.rough)) <= 0.0f)
    {
        return;
    }

    float3 way = KeepOut(reflect(ray.Direction, surface.normal), outward);
    if (isSolid && surface.rough > SharpMirror)
    {
        NoteMirror(id, asfloat(found[0]), position, outward, way, surface.rough, -dot(outward, ray.Direction));
        if (surface.rough >= BlurredMirror)
        {
            return;
        }
    }

    found[FoundStride - 1] = Packed(LightMirrored(position, way, inView, surface.rough));
}

// Finds the light of a pixel of the view.
void FindLightOf(uint2 id)
{
    for (uint layer = 0; layer <= SeeThroughLayers; layer++)
    {
        uint* found = FoundAt(id, layer);
        found[0] = asuint(NoSurface);
        for (uint i = 1; i < FoundStride; i++)
        {
            found[i] = i <= ShareCount() ? AllShares : NoImage;
        }
    }

    float2 pixel = ViewportRect.xy + id + 0.5f;
    float turn = Interleaved(pixel);
    RayDesc ray = RayThrough(pixel);
    uint layers = 0;
    for (uint i = 0; i < MostSurfaces; i++)
    {
        RayHit hit;
        if (!FindNearest(ray, hit))
        {
            return;
        }

        bool isSolid = RayMeshes[hit.instance].isSeeThrough == 0;
        if (!IsCulled(hit, ray.Direction) && (isSolid || layers < SeeThroughLayers))
        {
            Keep(id, isSolid ? 0 : ++layers, ray, hit, turn);
            if (isSolid)
            {
                return;
            }
        }

        PassThrough(ray, hit);
    }
}

[shader("compute")]
[numthreads(8, 8, 1)]
void FindLight_CS(uint3 id : SV_DispatchThreadID)
{
    NoteNoMirror(id.xy);
    if (all(id.xy < FoundSize))
    {
        FindLightOf(id.xy);
    }

    GroupMemoryBarrierWithGroupSync();
    if (RoughestMirror > SharpMirror)
    {
        KeepMirror(id.xy);
    }
}

// The lights that cast shadows come to a pixel as far as the rays found, and it mirrors what they found; with nothing
// found all the light comes, and the environment is mirrored alone.
struct TracedLight : ILightPath
{
    uint* found;
    bool isSolid;
    // Where in the view the pixel is, how far the surface there, as EvenDepth tells it, and how that changes.
    float2 pixel;
    float depth;
    float2 slope;

    bool IsClear()
    {
        return Found == nullptr;
    }

    float3 LetThrough(float3 given, ClusterLight light, LightReach reach, float3 position)
    {
        if (!HasShares(light))
        {
            return given;
        }

        uint place = light.shadowNumber - 1;
        uint share = found[1 + place / SharesInUint] >> (place % SharesInUint * 8) & 0xFF;
        return given * (share / 255.0f);
    }

    float3 Mirrored(float3 image, float3 way, float3 position, float rough)
    {
        float share = Found == nullptr ? 0.0f : isSolid ? ShareOfRays(rough) : ShareOfClearRays(rough);
        if (share <= 0.0f)
        {
            return image;
        }

        uint packed = found[FoundStride - 1];
        float3 mirrored = packed == NoImage ? image : Unpacked(packed);
        if (isSolid && rough > SharpMirror)
        {
            float3 blurred = BlurredAt(pixel, depth, slope, way, mirrored);
            mirrored = lerp(mirrored, blurred, smoothstep(SharpMirror, BlurredMirror, rough));
        }

        return lerp(image, mirrored, share);
    }

    // What was found for the surface drawn at a pixel, in the layers from one to another. At an edge it may be another
    // than the one seen through the pixel's middle, and then its light is a neighbor's: told by the depth, which a flat
    // surface changes evenly.
    static TracedLight At(LIT_PIXEL lit, uint first, uint last)
    {
        TracedLight path;
        path.found = Found;
        path.isSolid = first == 0;
        path.pixel = lit.position.xy - ViewportRect.xy;
        if (Found == nullptr)
        {
            return path;
        }

        int2 pixel = clamp(int2(path.pixel), 0, int2(FoundSize) - 1);
        float depth = EvenDepth(lit.viewPosition.z);
        float2 slope = float2(ddx(depth), ddy(depth));
        path.depth = depth;
        path.slope = slope;
        // The same but for rounding, of a triangle's corners to parts of a pixel too.
        float same = 1e-5f * abs(depth) + 0.01f * (abs(slope.x) + abs(slope.y));
        path.found = FoundAt(pixel, first);
        float apart = abs(asfloat(path.found[0]) - depth);
        for (uint layer = first + 1; layer <= last; layer++)
        {
            path.TakeNearer(FoundAt(pixel, layer), depth, apart);
        }

        if (apart <= same)
        {
            return path;
        }

        for (int i = 0; i < 9; i++)
        {
            int2 aside = int2(i % 3, i / 3) - 1;
            int2 beside = pixel + aside;
            if (any(beside < 0) || any(beside >= int2(FoundSize)))
            {
                continue;
            }

            for (uint layer = first; layer <= last; layer++)
            {
                path.TakeNearer(FoundAt(beside, layer), depth + dot(slope, float2(aside)), apart);
            }
        }

        return path;
    }

    [mutating]
    void TakeNearer(uint* there, float depth, inout float apart)
    {
        float away = abs(asfloat(there[0]) - depth);
        if (away < apart)
        {
            apart = away;
            found = there;
        }
    }
};
