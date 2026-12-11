// Clustered forward lighting, whatever the surface's model. The view is cut into ClusterX x ClusterY tiles on screen and
// ClusterZ slices in depth, spaced logarithmically; a pixel is lit by its own cluster's list of point and spot lights.
// Directional lights reach everything and are never listed. A lighting model says what one light gives its surface
// (ILightResponse); DirectLight sums that over every light that reaches the pixel.

static const uint ClusterX = 16;
static const uint ClusterY = 9;
static const uint ClusterZ = 24;
static const uint ClusterCount = ClusterX * ClusterY * ClusterZ;
static const uint MaxLightsPerCluster = 128;

// How the index-th directional light reaches a position in view space - reach, a LightReach, as the scene has it: so,
// unless the effect says otherwise.
#ifndef DIRECTIONAL_LIGHT_REACH
#define DIRECTIONAL_LIGHT_REACH(index, position, reach) (reach)
#endif

ClusterLight* Lights;
// How many lights each cluster has, and for each the lights it has, MaxLightsPerCluster per cluster.
uint* ClusterCounts;
uint* ClusterLights;
uint LightCount;
uint DirectionalCount;
// x near, y far, z slices per unit of log depth, w log(near).
float4 ClusterDepth;
// The inverse of the projection's x and y scales.
float2 InverseScale;
// The projection's w at a depth, as depth * x + y: the depth itself in perspective, 1 in a flat view.
float2 ClusterW;
// The viewport in framebuffer pixels: x, y, width, height.
float4 ViewportRect;
// The light that comes from every side alike where nothing else gives it.
float3 Ambient;

enum class LightKind : uint
{
    Point,
    Spot,
    Directional
};

// One light at a point: the way to it and the light it sends there.
struct LightReach
{
    float3 toLight;
    float3 radiance;
};

// A light in view space. Directional lights come first in the list.
struct ClusterLight
{
    float4 positionRange;       // xyz position, w range
    float4 colorCosOuter;       // rgb color times intensity, w cosine of the outer half-angle
    float4 directionCosInner;   // xyz where it shines, w cosine of the inner half-angle
    LightKind kind;
    uint3 reserved;

    // What the light sends to a position: a directional light the same everywhere; a point or spot light fading out
    // towards its range and, for a spot, its cone.
    LightReach ReachAt(float3 position)
    {
        LightReach reach;
        if (kind == LightKind.Directional)
        {
            reach.toLight = -directionCosInner.xyz;
            reach.radiance = colorCosOuter.rgb;
            return reach;
        }

        float3 toLight = positionRange.xyz - position;
        float distance = length(toLight);
        reach.toLight = toLight / max(distance, 1e-4f);
        float inRange = saturate(1.0f - (distance * distance) / (positionRange.w * positionRange.w));
        float fade = inRange * inRange;
        if (kind == LightKind.Spot)
        {
            fade *= smoothstep(colorCosOuter.w, directionCosInner.w, dot(-reach.toLight, directionCosInner.xyz));
        }

        reach.radiance = colorCosOuter.rgb * fade;
        return reach;
    }
};

// What one light gives a surface of a lighting model, from the way to it and the light it sends.
interface ILightResponse
{
    float3 Respond(float3 toLight, float3 radiance);
}

uint ClusterAt(float2 pixel, float depth)
{
    float2 place = saturate((pixel - ViewportRect.xy) / ViewportRect.zw);
    uint x = min((uint)(place.x * ClusterX), ClusterX - 1);
    uint y = min((uint)(place.y * ClusterY), ClusterY - 1);
    float slice = (log(max(depth, ClusterDepth.x)) - ClusterDepth.w) * ClusterDepth.z;
    uint z = min((uint)max(slice, 0.0f), ClusterZ - 1);
    return x + y * ClusterX + z * ClusterX * ClusterY;
}

// The light of every light that reaches a pixel at a position in view space: the directional ones, as
// DIRECTIONAL_LIGHT_REACH says each reaches it, then its cluster's.
float3 DirectLight<T : ILightResponse>(T surface, float3 position, float2 pixel)
{
    float3 lit = 0.0f;
    for (uint i = 0; i < DirectionalCount; i++)
    {
        LightReach reach = DIRECTIONAL_LIGHT_REACH(i, position, Lights[i].ReachAt(position));
        lit += surface.Respond(reach.toLight, reach.radiance);
    }

    uint cluster = ClusterAt(pixel, position.z);
    uint count = ClusterCounts[cluster];
    for (uint k = 0; k < count; k++)
    {
        LightReach reach = Lights[ClusterLights[cluster * MaxLightsPerCluster + k]].ReachAt(position);
        lit += surface.Respond(reach.toLight, reach.radiance);
    }

    return lit;
}
