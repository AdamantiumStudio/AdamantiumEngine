// Light held back by the scene's copies, as rays find them. Included after ClusteredLights.fxh and Rays.fxh. The lights
// are given in view space; the rays go in the space the copies are placed in, the same but for its turn.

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

// How far off a surface a ray starts not to meet the surface itself: what its place may be out by, rounded. origin: the
// place of its copy.
float LeaveOf(float3 position, float3 origin)
{
    return 4e-6f * (MostOf(abs(position)) + MostOf(abs(origin)));
}

float LeaveOf(RayHit hit)
{
    return LeaveOf(hit.position, RayCopies[hit.instance].world[3].xyz);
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

float DepthOf(RayHit hit)
{
    float4 at = OnScreen(float4(hit.position, 1.0f));
    return at.z / at.w;
}

// A ray from a place to what gives a light, and no farther than it: to its middle, or as far across it as is given, up
// to 1 at its rim. inView: the same place in view space; toLight: the way to the middle.
RayDesc RayToLight(ClusterLight light, float3 position, float3 inView, float3 toLight, float2 across)
{
    bool isFar = light.kind == LightKind.Directional;
    float away = isFar ? Farthest : distance(light.positionRange.xyz, inView);
    across *= isFar ? light.sourceSize : light.sourceSize / max(away, 1e-3f);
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
    return dot(ray.Direction, outward) > 0.0f ? ShareThrough(ray) : 0.0f;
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
