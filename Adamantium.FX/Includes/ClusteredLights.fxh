// Clustered forward lighting, whatever the surface's model. The view is cut into ClusterX x ClusterY tiles on screen and
// ClusterZ slices in depth, spaced logarithmically; a pixel is lit by its own cluster's list of point and spot lights.
// Directional lights reach everything and are never listed. A lighting model says what one light gives its surface
// (ILightResponse); DirectLight sums that over every light that reaches the pixel.

static const uint ClusterX = 16;
static const uint ClusterY = 9;
static const uint ClusterZ = 24;
static const uint ClusterCount = ClusterX * ClusterY * ClusterZ;
static const uint MaxLightsPerCluster = 128;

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

// From a place in view space to the eye that sees it: a point, or, for a view that is flat, one direction everywhere.
float3 ToEyeFrom(float3 viewPosition)
{
    return normalize(float3(0.0f, 0.0f, -ClusterW.y) - viewPosition * ClusterW.x);
}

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

// How close to a shade's edge it gives way to what is past it, as a share of its side.
static const float LightShadeEdge = 0.06f;

// What hangs high over a scene in the way of a directional light: a square across it of how much gets through, a texel a
// straight way of it (LightShade in C#). Places are in view space.
struct LightShade
{
    float* texels;
    uint side;
    // How much gets through where the square does not reach.
    float past;
    // Where across and down the square a place lies, 0 to 1, and how high it is: the place along xyz, and w.
    float4 across;
    float4 down;
    float4 height;
    // How high what shades begins and ends.
    float bottom;
    float top;
    // The share of the light lost besides under the top.
    float dimmed;
    uint reserved;

    // How much of the light gets through to a position.
    float Through(float3 position)
    {
        float high = dot(height.xyz, position) + height.w;
        if (high >= top)
        {
            return 1.0f;
        }

        float2 spot = float2(dot(across.xyz, position) + across.w, dot(down.xyz, position) + down.w);
        float2 inside = min(spot, 1.0f - spot);
        float within = saturate(min(inside.x, inside.y) / LightShadeEdge);
        float through = past;
        if (within > 0.0f)
        {
            float2 at = clamp(spot * side - 0.5f, 0.0f, side - 1.001f);
            uint2 first = uint2(at);
            float2 part = at - float2(first);
            uint index = first.y * side + first.x;
            float low = lerp(texels[index], texels[index + 1], part.x);
            float next = lerp(texels[index + side], texels[index + side + 1], part.x);
            through = lerp(past, lerp(low, next, part.y), within);
        }

        return lerp(through * (1.0f - dimmed), 1.0f, saturate((high - bottom) / max(top - bottom, 1e-6f)));
    }
};

// How close to a shadow map's edge it gives way to the wider one after it, as a share of its side.
static const float ShadowEdge = 0.06f;
// How far around a place its shadow is read, in texels.
static const float ShadowReach = 2.0f;

// One of the squares round the eye the shadows of a directional light are drawn into (ShadowCascade in C#): how near the
// light the first thing on each straight way of it is. Places are in view space.
struct ShadowCascade
{
    // Where across and down the square a place lies, 0 to 1, and how near the light it is, the greater the nearer: the
    // place along xyz, and w.
    float4 across;
    float4 down;
    float4 near;
    // Its texture among meshTextures, and how many texels a side it has.
    uint map;
    uint side;
    // From which nearness to which places take their shadow from it: farther along the light not all that casts one
    // there is drawn.
    float2 between;

    // How much of the light passes what is drawn, to a place on the square: the mean of nine readings a texel apart,
    // each between its four texels.
    float Past(float2 spot, float depth)
    {
        float2 at = spot * side - 0.5f;
        float2 first = floor(at);
        float2 part = at - first;
        int2 corner = int2(first) - 1;
        float4 columns = float4(1.0f - part.x, 1.0f, 1.0f, part.x);
        float4 rows = float4(1.0f - part.y, 1.0f, 1.0f, part.y);
        float past = 0.0f;
        [ForceUnroll]
        for (uint row = 0u; row < 4u; row++)
        {
            float4 stands;
            [ForceUnroll]
            for (uint column = 0u; column < 4u; column++)
            {
                stands[column] = meshTextures[NonUniformResourceIndex(map)]
                    .Load(int3(corner + int2(column, row), 0)).r;
            }

            past += dot(select(stands > depth, float4(0.0f, 0.0f, 0.0f, 0.0f), columns), 1.0f) * rows[row];
        }

        return past / 9.0f;
    }

    // The same by one reading between its four texels, the shadow's edge as hard as they are.
    float PastPlainly(float2 spot, float depth)
    {
        float2 at = spot * side - 0.5f;
        float2 first = floor(at);
        float2 part = at - first;
        float4 stands;
        [ForceUnroll]
        for (uint corner = 0u; corner < 4u; corner++)
        {
            stands[corner] = meshTextures[NonUniformResourceIndex(map)]
                .Load(int3(int2(first) + int2(corner & 1u, corner >> 1u), 0)).r;
        }

        float4 shares = float4((1.0f - part.x) * (1.0f - part.y), part.x * (1.0f - part.y), (1.0f - part.x) * part.y,
            part.x * part.y);
        return dot(select(stands > depth, float4(0.0f, 0.0f, 0.0f, 0.0f), shares), 1.0f);
    }
};

// The shadows of a directional light, drawn from it (SunShadow in C#): square after square, each wider and coarser.
struct SunShadow
{
    ShadowCascade* cascades;
    uint count;
    // How much of the light a shadow holds back.
    float share;
    // 1 where it is read plainly.
    uint isPlain;
    uint reserved;

    // How much of the light comes to a position past all that casts a shadow; past the widest square all of it.
    float Past(float3 position)
    {
        float past = 0.0f;
        float left = 1.0f;
        for (uint i = 0u; i < count && left > 0.0f; i++)
        {
            ShadowCascade cascade = cascades[i];
            float2 spot = float2(dot(cascade.across.xyz, position) + cascade.across.w,
                dot(cascade.down.xyz, position) + cascade.down.w);
            float depth = dot(cascade.near.xyz, position) + cascade.near.w;
            float2 inside = min(spot, 1.0f - spot);
            float along = min(depth - cascade.between.x, cascade.between.y - depth)
                / (cascade.between.y - cascade.between.x);
            float within = saturate((min(min(inside.x, inside.y), along) - ShadowReach / cascade.side) / ShadowEdge);
            if (within > 0.0f)
            {
                past += left * within
                    * (isPlain != 0u ? cascade.PastPlainly(spot, depth) : cascade.Past(spot, depth));
                left *= 1.0f - within;
            }
        }

        return lerp(1.0f, past + left, share);
    }
};

// What stands in a directional light's way (ClusterLight in C#).
static const uint InShade = 1u;
static const uint InShadow = 2u;

// A light in view space. Directional lights come first in the list.
struct ClusterLight
{
    float4 positionRange;       // xyz position, w range
    float4 colorCosOuter;       // rgb color times intensity, w cosine of the outer half-angle
    float4 directionCosInner;   // xyz where it shines, w cosine of the inner half-angle
    LightKind kind;
    // Which it is of the view's lights that cast shadows, from 1; 0 for one that casts none, the greatest there is for
    // one whose shadows are seen in mirrors alone.
    uint shadowNumber;
    // The radius of what gives the light, in meters; of a directional light the tangent of half the angle it is seen
    // across.
    float sourceSize;
    // What stands in a directional light's way: InShade and InShadow, and those.
    uint isShaded;
    LightShade* shade;
    SunShadow* shadow;

    // What the light sends to a position: a directional light the same everywhere; a point or spot light fading out
    // towards its range and, for a spot, its cone.
    LightReach ReachAt(float3 position)
    {
        return ReachAt(position, position);
    }

    // The same, its shadow taken at another place: out of what a surface shades itself by its own way.
    LightReach ReachAt(float3 position, float3 shadowed)
    {
        LightReach reach;
        if (kind == LightKind.Directional)
        {
            reach.toLight = -directionCosInner.xyz;
            reach.radiance = colorCosOuter.rgb;
            if ((isShaded & InShade) != 0u)
            {
                reach.radiance *= shade[0].Through(position);
            }

            if ((isShaded & InShadow) != 0u)
            {
                reach.radiance *= shadow[0].Past(shadowed);
            }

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

// What comes to a surface: how much is left of a light there, whatever stands in its way, and what the surface mirrors.
interface ILightPath
{
    // Whether nothing stands in the way of any light of the pixel.
    bool IsClear();

    // Of what a light gives a surface at a position in view space, as much as comes through to it.
    float3 LetThrough(float3 given, ClusterLight light, LightReach reach, float3 position);

    // What a surface of a roughness mirrors along a way from its position, both in view space: the image given, of the
    // environment, or what is known to be there in its place.
    float3 Mirrored(float3 image, float3 way, float3 position, float rough);
}

// Nothing stands in the way of any light, and nothing but the environment is mirrored.
struct ClearPath : ILightPath
{
    bool IsClear()
    {
        return true;
    }

    float3 LetThrough(float3 given, ClusterLight light, LightReach reach, float3 position)
    {
        return given;
    }

    float3 Mirrored(float3 image, float3 way, float3 position, float rough)
    {
        return image;
    }
};

uint ClusterAt(float2 pixel, float depth)
{
    float2 place = saturate((pixel - ViewportRect.xy) / ViewportRect.zw);
    uint x = min((uint)(place.x * ClusterX), ClusterX - 1);
    uint y = min((uint)(place.y * ClusterY), ClusterY - 1);
    float slice = (log(max(depth, ClusterDepth.x)) - ClusterDepth.w) * ClusterDepth.z;
    uint z = min((uint)max(slice, 0.0f), ClusterZ - 1);
    return x + y * ClusterX + z * ClusterX * ClusterY;
}

// How many lights reach a cluster: the directional ones, then its own.
uint LightsOf(uint cluster)
{
    return DirectionalCount + ClusterCounts[cluster];
}

ClusterLight LightOf(uint cluster, uint number)
{
    return Lights[number < DirectionalCount ? number
        : ClusterLights[cluster * MaxLightsPerCluster + number - DirectionalCount]];
}

float3 SumOfLights<T : ILightResponse, P : ILightPath>(T surface, float3 position, float2 pixel, P path)
{
    float3 lit = 0.0f;
    uint cluster = ClusterAt(pixel, position.z);
    uint count = LightsOf(cluster);
    for (uint i = 0; i < count; i++)
    {
        ClusterLight light = LightOf(cluster, i);
        LightReach reach = light.ReachAt(position);
        lit += path.LetThrough(surface.Respond(reach.toLight, reach.radiance), light, reach, position);
    }

    return lit;
}

// The light of every light that reaches a pixel at a position in view space, along the paths given.
float3 DirectLight<T : ILightResponse, P : ILightPath>(T surface, float3 position, float2 pixel, P path)
{
    // Asked once and not for each light: with hundreds of them that is dear.
    if (path.IsClear())
    {
        ClearPath clear;
        return SumOfLights(surface, position, pixel, clear);
    }

    return SumOfLights(surface, position, pixel, path);
}
