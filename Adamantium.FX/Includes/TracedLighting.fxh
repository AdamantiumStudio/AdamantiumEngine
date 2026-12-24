// The surfaces of the scene's copies as rays meet them, and the light the copies hold back. Included after the lighting
// models and Rays.fxh. The lights are given in view space; the rays go in the space the copies are placed in, the same
// but for its turn.

#include "CubeSampling.fxh"

// As far as a light with no place shines from.
static const float Farthest = 1e20f;
// How many rays a soft shadow is first told by, and how many more where they do not agree.
static const uint RimRays = 4;
static const uint InnerRays = 12;

// How many surfaces a ray meets at most, passed through or not.
static const uint MostSurfaces = 24;

float4x4 WorldFromView;
// The depths the view is cut at, near and far.
float2 ClipDepths;

float MostOf(float3 light)
{
    return max(light.x, max(light.y, light.z));
}

// How far off a surface a ray starts not to meet the surface itself: what its place may be out by, rounded.
float LeaveOf(RayHit hit)
{
    return 4e-6f * (MostOf(abs(hit.position)) + MostOf(abs(RayCopies[hit.instance].world[3].xyz)));
}

// How far the plane of a triangle's corner, square to the normal there, stands over a point of it, that share of the
// way.
float3 RiseOver(float* corner, float share, MeshInstance copy, float3 position, float3 outward)
{
    float3 at = copy.Placed(float4(ThreeAt(corner), 1.0f)).xyz;
    float3 normal = copy.TurnedNormal(ThreeAt(corner + NormalPlace));
    normal = dot(normal, outward) < 0.0f ? -normal : normal;
    return -share * min(dot(position - at, normal), 0.0f) * normal;
}

// Where the smooth surface the flat triangle stands for would be, for the triangles beside it to cast no edges on it
// (Hanika, "Hacking the Shadow Terminator", Ray Tracing Gems II, 2021).
float3 RoundedPlace(RayHit hit, float3 outward)
{
    MeshInstance copy = RayCopies[hit.instance];
    RayCorners corners = CornersAt(hit.instance, hit.triangle, hit.barycentrics);
    return hit.position
        + RiseOver(corners.first, corners.shares.x, copy, hit.position, outward)
        + RiseOver(corners.second, corners.shares.y, copy, hit.position, outward)
        + RiseOver(corners.third, corners.shares.z, copy, hit.position, outward);
}

// Whether the ray met a side of the surface that is not drawn, and goes through it.
bool IsCulled(RayHit hit, float3 way)
{
    return RayMeshes[hit.instance].culledTurn * dot(hit.across, way) > 0.0f;
}

void PassThrough(inout RayDesc ray, RayHit hit)
{
    ray.TMin = hit.distance + LeaveOf(hit);
}

// The ray of the view through a place on the target, from where the view is cut nearest to where it is farthest.
RayDesc RayThrough(float2 pixel)
{
    float2 clip = ((pixel - ViewportRect.xy) / ViewportRect.zw * 2.0f - 1.0f) * InverseScale;
    float3 from = float3(clip * (ClipDepths.x * ClusterW.x + ClusterW.y), ClipDepths.x);
    float3 way = float3(clip * ClusterW.x, 1.0f);
    float longer = length(way);
    RayDesc ray;
    ray.Origin = mul(float4(from, 1.0f), WorldFromView).xyz;
    ray.Direction = mul(float4(way / longer, 0.0f), WorldFromView).xyz;
    ray.TMin = 0.0f;
    ray.TMax = min((ClipDepths.y - ClipDepths.x) * longer, Farthest);
    return ray;
}

// How wide a pixel of the view is at a depth, in meters.
float PixelAcross(float depth)
{
    return abs(2.0f * InverseScale.y / ViewportRect.w) * (depth * ClusterW.x + ClusterW.y);
}

float DepthOf(RayHit hit)
{
    float4 at = OnScreen(float4(hit.position, 1.0f));
    return at.z / at.w;
}

// How far across what gives a light is from its middle to its rim, by each meter of the way to it.
float WidthOf(ClusterLight light, float away)
{
    return light.kind == LightKind.Directional ? light.sourceSize : light.sourceSize / max(away, 1e-3f);
}

// A ray from a place to what gives a light, and no farther than it: to its middle, or as far across it as is given, up
// to 1 at its rim. inView: the same place in view space; toLight: the way to the middle.
RayDesc RayToLight(ClusterLight light, float3 position, float3 inView, float3 toLight, float2 across)
{
    bool isFar = light.kind == LightKind.Directional;
    float away = isFar ? Farthest : distance(light.positionRange.xyz, inView);
    across *= WidthOf(light, away);
    RayDesc ray;
    ray.Origin = position;
    ray.Direction = normalize(AroundNormal(float3(across, 1.0f), toLight));
    ray.TMin = 0.0f;
    ray.TMax = isFar ? Farthest : max(away - light.sourceSize, 0.0f);
    return ray;
}

// How much of a light comes through to a surface along a ray, none from under it.
float ShareAlong(RayDesc ray, float3 outward)
{
    // Sent either way, one from under the surface nowhere: with the ray in a branch Apple's cards, busy with other work
    // too, now and then give a few pixels a wrong light.
    bool isOver = dot(ray.Direction, outward) > 0.0f;
    ray.TMax = isOver ? ray.TMax : 0.0f;
    float share = ShareThrough(ray);
    return isOver ? share : 0.0f;
}

// A number from 0 to 1 for a pixel, those beside it far from it: what is drawn by a few rays turns by it, and the eye
// takes the pixels together (Jimenez, "Next Generation Post Processing in Call of Duty: Advanced Warfare", 2014).
float Interleaved(float2 pixel)
{
    return frac(52.9829189f * frac(dot(pixel, float2(0.06711056f, 0.00583715f))));
}

// Where on what gives a light a ray to it goes, 1 at its rim: the first round the rim, the rest evenly over it, each
// the golden angle on from the last. turn: what they are turned by, from 0 to 1.
float2 PlaceAcross(uint ray, float turn)
{
    bool isOnRim = ray < RimRays;
    uint inner = ray - RimRays;
    float around = isOnRim ? (ray + turn) * 2.0f * Pi / RimRays : inner * 2.39996323f + turn * 2.0f * Pi;
    return (isOnRim ? 0.9f : sqrt((inner + 0.5f) / InnerRays)) * float2(cos(around), sin(around));
}

// The share of a light that comes through to a place on a surface: by one ray or, for a soft shadow, by a few round its
// rim and, where they differ, more across it. outward: square to the surface, to the side seen.
float ShareOf(ClusterLight light, float3 position, float3 outward, float3 inView, float3 toLight, float turn)
{
    // All of the source is under the surface.
    if (dot(toLight, outward) + WidthOf(light, distance(light.positionRange.xyz, inView)) <= 0.0f)
    {
        return 0.0f;
    }

    uint rays = light.sourceSize <= 0.0f ? 1 : RimRays + InnerRays;
    float share = 0.0f;
    for (uint i = 0; i < rays; i++)
    {
        float2 across = rays == 1 ? 0.0f : PlaceAcross(i, turn);
        share += ShareAlong(RayToLight(light, position, inView, toLight, across), outward);
        if (i == RimRays - 1 && (share <= 0.0f || share >= RimRays))
        {
            return share / RimRays;
        }
    }

    return share / rays;
}

// How much of the light a surface mirrors and how much it scatters, all round, and how rough it is, 1 for a dull one.
struct SurfaceColors
{
    float3 mirrored;
    float3 scattered;
    float rough;
};

// A surface a path met, as it answers light.
struct TracedSurface
{
    // Where the paths that go on from it start.
    float3 position;
    // Square to its triangle and its normal, both to the side the path came from.
    float3 outward;
    float3 normal;
    float3 toEye;
    float4 base;
    float3 emission;
    float metal;
    float rough;
    // How much of the light from everywhere its occlusion map leaves, for a frame that sends no rays to find that.
    float occlusion;
    bool isPhysical;

    CookTorrance Physical()
    {
        CookTorrance surface;
        surface.base = base.rgb;
        surface.metal = metal;
        surface.rough = rough;
        surface.n = normal;
        surface.toEye = toEye;
        return surface;
    }

    SurfaceColors Colors()
    {
        SurfaceColors colors;
        colors.mirrored = 0.0f;
        colors.scattered = base.rgb;
        colors.rough = 1.0f;
        if (isPhysical)
        {
            CookTorrance physical = Physical();
            colors.mirrored = MirroredShare(physical);
            colors.scattered = DiffuseShare(physical, colors.mirrored);
            colors.rough = rough;
        }

        return colors;
    }

    float3 Respond(float3 toLight, float3 radiance)
    {
        if (isPhysical)
        {
            return Physical().Respond(toLight, radiance);
        }

        BlinnPhong surface;
        surface.surface = base.rgb;
        surface.n = normal;
        surface.toEye = toEye;
        return surface.Respond(toLight, radiance);
    }
};

// How far a texture goes across a surface by each meter of it, of the whole picture.
float TextureAcross(RayHit hit, MeshInstance copy)
{
    RayCorners corners = CornersAt(hit.instance, hit.triangle, hit.barycentrics);
    float2 place = TwoAt(corners.first + TexturePlace);
    float2 second = TwoAt(corners.second + TexturePlace) - place;
    float2 third = TwoAt(corners.third + TexturePlace) - place;
    float3 first = ThreeAt(corners.first);
    float3 across = cross(copy.Turned(ThreeAt(corners.second) - first), copy.Turned(ThreeAt(corners.third) - first));
    return sqrt(abs(second.x * third.y - second.y * third.x) / max(length(across), 1e-18f));
}

// A texel of a map, of the level whose texels are as wide as the part of the picture given; 0 for the sharpest.
float4 TexelAt(uint map, float2 uv, float width, float4 none)
{
    if (map == NoMap)
    {
        return none;
    }

    float level = 0.0f;
    if (width > 0.0f)
    {
        float across, down;
        meshTextures[NonUniformResourceIndex(map)].GetDimensions(across, down);
        level = log2(max(width * sqrt(across * down), 1.0f));
    }

    return meshTextures[NonUniformResourceIndex(map)].SampleLevel(sampleType, uv, level);
}

// The normal the light falls by: the mesh's on the side seen, bent by the normal map as NormalAt bends it.
float3 NormalOf(RayHit hit, MeshInstance copy, float3 toEye, float width)
{
    if (copy.maps.y == NoMap)
    {
        return SeenNormal(hit.normal, toEye, hit.across);
    }

    float3 told = TexelAt(copy.maps.y, hit.uv, width, float4(0.5f, 0.5f, 1.0f, 1.0f)).xyz * 2.0f - 1.0f;
    if (copy.emission.a > 0.5f)
    {
        float3 blended = lerp(normalize(hit.normal), normalize(copy.TurnedNormal(told)), copy.surface.z);
        return SeenNormal(blended, toEye, hit.across);
    }

    told.xy *= copy.surface.z;
    float3 n = SeenNormal(hit.normal, toEye, hit.across);
    float3 bent;
    if (BendByTangent(n, hit.normal, hit.tangent, told, bent))
    {
        return bent;
    }

    RayCorners corners = CornersAt(hit.instance, hit.triangle, hit.barycentrics);
    bool isTurned = dot(hit.across, n) < 0.0f;
    float* second = isTurned ? corners.third : corners.second;
    float* third = isTurned ? corners.second : corners.third;
    float3 place = ThreeAt(corners.first);
    float2 texturePlace = TwoAt(corners.first + TexturePlace);
    return BendByTexture(n, copy.Turned(ThreeAt(second) - place), copy.Turned(ThreeAt(third) - place),
        TwoAt(second + TexturePlace) - texturePlace, TwoAt(third + TexturePlace) - texturePlace, told);
}

// The surface a ray met. across: how wide what the ray stands for is there, in meters, for its textures to be as smooth
// as from that far; 0 for the sharpest.
TracedSurface SurfaceAt(RayHit hit, float3 way, float leastRough, float across)
{
    MeshInstance copy = RayCopies[hit.instance];
    // Seen at a slant it takes more of the surface.
    float width = across <= 0.0f ? 0.0f
        : across * TextureAcross(hit, copy) / sqrt(max(abs(dot(hit.across, way)), 0.01f));
    TracedSurface surface;
    surface.toEye = -way;
    surface.outward = dot(hit.across, way) > 0.0f ? -hit.across : hit.across;
    surface.position = RoundedPlace(hit, surface.outward) + surface.outward * LeaveOf(hit);
    surface.base = TexelAt(copy.slots.z, hit.uv, width, float4(Linear(copy.albedo.rgb), 1.0f))
        * float4(1.0f, 1.0f, 1.0f, copy.albedo.a);
    surface.emission = copy.emission.rgb * TexelAt(copy.maps.w, hit.uv, width, 1.0f).rgb;
    surface.isPhysical = RayMeshes[hit.instance].isPhysical != 0;
    surface.normal = surface.isPhysical
        ? NormalOf(hit, copy, surface.toEye, width)
        : SeenNormal(hit.normal, surface.toEye, hit.across);
    float4 metalRough = surface.isPhysical ? TexelAt(copy.maps.x, hit.uv, width, 1.0f) : 1.0f;
    surface.metal = saturate(copy.surface.x * metalRough.b);
    surface.rough = max(saturate(copy.surface.y * metalRough.g), leastRough);
    surface.occlusion = surface.isPhysical
        ? lerp(1.0f, TexelAt(copy.maps.z, hit.uv, width, 1.0f).r, copy.surface.w)
        : 1.0f;
    return surface;
}

// A way off a surface that would go into it, by a normal bent away from its triangle: back out of it.
float3 KeepOut(float3 way, float3 outward)
{
    return normalize(way - 2.0f * min(dot(way, outward), 0.0f) * outward);
}
