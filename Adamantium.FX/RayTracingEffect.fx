// The scene drawn by rays: from each pixel a path that goes on off what it meets, lit at each surface by one of the
// lights and by what the path finds further on. The surfaces answer light by the formulas of the usual passes; what
// those take from maps made beforehand - the light round a surface, reflections - the paths find for themselves. Each
// frame adds a path a pixel to the mean of those before it. All in linear light, in the space the copies are placed in.

#include "Includes/MeshPixel.fxh"
#include "Includes/ClusteredLights.fxh"
#include "Includes/SimpleLighting.fxh"
#include "Includes/PBRLighting.fxh"
#include "Includes/CubeSampling.fxh"
#include "Includes/FullscreenTriangle.fxh"
#include "Includes/Rays.fxh"

// How many times a path goes on in another direction, and how many surfaces it meets at most, passed through or not.
static const uint MostBounces = 4;
static const uint MostSurfaces = 24;
// As far as a light with no place shines from.
static const float Farthest = 1e20f;
// How rough a surface is taken for at least, once the path was scattered: a sharp highlight that way is found by one
// path in thousands, and is a bright speck and not a highlight.
static const float LeastRoughScattered = 0.5f;
// The same once a surface that is no clean mirror sent the path on, for the light of the lamps alone: what is seen in
// it stays as sharp as it is.
static const float LeastRoughBlurred = 0.25f;
// A surface smoother than that is a clean mirror.
static const float RoughOfMirror = 0.01f;
// A surface smoother than that shows what is round it clear enough for its edges to be told apart.
static const float RoughOfImage = 0.2f;

float4x4 WorldFromView;
// The depths the view is cut at, near and far.
float2 ClipDepths;
// What is round the scene, how bright, and from the world to its turn.
TextureCube<float4> Sky;
float3 SkyLight;
float4x4 SkyFromWorld;
// Another number each frame.
uint Seed;
// How many frames the mean is of, and in meshTextures the mean and the depth.
uint MeanFrames;
uint Mean;
uint FirstDepth;
// The frames drawn while something moves, for a denoiser to clear: fewer rays than pixels, all through the same place
// of theirs. How many rays, how many pixels of the view each stands for, and how far from its middle it goes.
uint2 RayCount;
float2 PixelsPerRay;
float2 Jitter;
// Where the copies stood in the previous such frame, in the order of Instances, and how it was seen.
float4x4* PreviousWorlds;
float4x4 PreviousViewProjection;
// What the light is given to the denoiser times, to be about as bright as it is shown.
float Exposure;
// In meshTextures what the rays left, and how much of each pixel the scene covered in the previous frame.
uint TracedLight;
uint TracedDepth;
uint TracedOwnMotion;
uint PreviousCoverage;
uint HasPreviousCoverage;
// In meshTextures the clean picture, and how much of each pixel the scene covers in it; what its light was taken times,
// and how much of the mean is shown in its place, up to 1.
uint Clean;
uint Coverage;
float CleanExposure;
float MeanShare;

// Numbers from 0 to 1, below it, one after another (PCG, Jarzynski and Olano, "Hash Functions for GPU Rendering",
// 2020).
struct Chance
{
    uint state;

    [mutating]
    float Next()
    {
        state = state * 747796405u + 2891336453u;
        uint word = ((state >> ((state >> 28u) + 4u)) ^ state) * 277803737u;
        return (((word >> 22u) ^ word) >> 8u) / 16777216.0f;
    }

    static uint Mixed(uint number)
    {
        uint state = number * 747796405u + 2891336453u;
        uint word = ((state >> ((state >> 28u) + 4u)) ^ state) * 277803737u;
        return (word >> 22u) ^ word;
    }

    static Chance At(uint2 pixel)
    {
        Chance chance;
        chance.state = Mixed(pixel.x + Mixed(pixel.y + Mixed(Seed)));
        return chance;
    }
};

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

float4 TexelAt(uint map, float2 uv, float4 none)
{
    return map == NoMap ? none : meshTextures[NonUniformResourceIndex(map)].SampleLevel(sampleType, uv, 0.0f);
}

float MostOf(float3 light)
{
    return max(light.x, max(light.y, light.z));
}

// How far off a surface a ray starts not to meet the surface itself: what its place may be out by, rounded.
float LeaveOf(RayHit hit)
{
    float3 at = abs(hit.position);
    float3 origin = abs(Instances[hit.instance].world[3].xyz);
    return 4e-6f * (MostOf(at) + MostOf(origin));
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

// Where the smooth surface the flat triangle stands for would be: over it, as far as the normals at its corners tell
// (Hanika, "Hacking the Shadow Terminator", Ray Tracing Gems II, 2021). The triangles beside it cast no edges on it
// from there.
float3 RoundedPlace(RayHit hit, float3 outward)
{
    MeshInstance copy = Instances[hit.instance];
    RayCorners corners = CornersAt(hit.instance, hit.triangle, hit.barycentrics);
    return hit.position
        + RiseOver(corners.first, corners.shares.x, copy, hit.position, outward)
        + RiseOver(corners.second, corners.shares.y, copy, hit.position, outward)
        + RiseOver(corners.third, corners.shares.z, copy, hit.position, outward);
}

// The normal the light falls by: the mesh's on the side seen, bent by the normal map as NormalAt bends it.
float3 NormalOf(RayHit hit, MeshInstance copy, float3 toEye)
{
    if (copy.maps.y == NoMap)
    {
        return SeenNormal(hit.normal, toEye, hit.across);
    }

    float3 told = TexelAt(copy.maps.y, hit.uv, float4(0.5f, 0.5f, 1.0f, 1.0f)).xyz * 2.0f - 1.0f;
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

TracedSurface SurfaceAt(RayHit hit, float3 way, float leastRough)
{
    MeshInstance copy = Instances[hit.instance];
    TracedSurface surface;
    surface.toEye = -way;
    surface.outward = dot(hit.across, way) > 0.0f ? -hit.across : hit.across;
    surface.position = RoundedPlace(hit, surface.outward) + surface.outward * LeaveOf(hit);
    surface.base = TexelAt(copy.slots.z, hit.uv, float4(Linear(copy.albedo.rgb), 1.0f))
        * float4(1.0f, 1.0f, 1.0f, copy.albedo.a);
    surface.emission = copy.emission.rgb * TexelAt(copy.maps.w, hit.uv, 1.0f).rgb;
    surface.isPhysical = RayMeshes[hit.instance].isPhysical != 0;
    surface.normal = surface.isPhysical
        ? NormalOf(hit, copy, surface.toEye)
        : SeenNormal(hit.normal, surface.toEye, hit.across);
    float4 metalRough = surface.isPhysical ? TexelAt(copy.maps.x, hit.uv, 1.0f) : 1.0f;
    surface.metal = saturate(copy.surface.x * metalRough.b);
    surface.rough = max(saturate(copy.surface.y * metalRough.g), leastRough);
    return surface;
}

// The lights on a surface: one of them, the likelier the more it gives, in place of all, for one ray to it.
float3 LightOn(TracedSurface surface, inout Chance chance)
{
    float3 inView = mul(float4(surface.position, 1.0f), view).xyz;
    float all = 0.0f;
    float chosen = 0.0f;
    float3 given = 0.0f;
    RayDesc ray;
    ray.Origin = surface.position;
    ray.Direction = surface.outward;
    ray.TMin = 0.0f;
    ray.TMax = Farthest;
    for (uint i = 0; i < LightCount; i++)
    {
        LightReach reach = Lights[i].ReachAt(inView);
        float3 toLight = mul(float4(reach.toLight, 0.0f), WorldFromView).xyz;
        if (dot(toLight, surface.outward) <= 0.0f)
        {
            continue;
        }

        float3 fromIt = surface.Respond(toLight, reach.radiance);
        float strength = MostOf(fromIt);
        if (strength <= 0.0f)
        {
            continue;
        }

        all += strength;
        if (chance.Next() * all < strength)
        {
            chosen = strength;
            given = fromIt;
            ray.Direction = toLight;
            ray.TMax = Lights[i].kind == LightKind.Directional
                ? Farthest
                : distance(Lights[i].positionRange.xyz, inView);
        }
    }

    return chosen > 0.0f ? given * (all / chosen) * ShareThrough(ray) : 0.0f;
}

// A direction round the normal, the likelier the squarer; density is how likely.
float3 Scattered(float3 normal, inout Chance chance, out float density)
{
    float square = chance.Next();
    float around = 2.0f * Pi * chance.Next();
    float cosine = sqrt(1.0f - square);
    density = cosine / Pi;
    return AroundNormal(float3(sqrt(square) * float2(cos(around), sin(around)), cosine), normal);
}

// The direction a rough surface mirrors the eye's into: off one of the little facets seen from there, as GGX spreads
// them (Heitz, "Sampling the GGX Distribution of Visible Normals", 2018).
float3 Mirrored(TracedSurface surface, inout Chance chance, out float density)
{
    float a = surface.rough * surface.rough;
    float across = chance.Next();
    float around = 2.0f * Pi * chance.Next();
    if (surface.rough < RoughOfMirror)
    {
        density = Farthest;
        return reflect(-surface.toEye, surface.normal);
    }

    float3 side = AroundNormal(float3(1.0f, 0.0f, 0.0f), surface.normal);
    float3 other = cross(surface.normal, side);
    float upright = max(dot(surface.toEye, surface.normal), 1e-4f);
    float3 eye = float3(dot(surface.toEye, side), dot(surface.toEye, other), upright);
    float3 stretched = normalize(float3(a * eye.xy, eye.z));
    float flat = dot(stretched.xy, stretched.xy);
    float3 first = flat > 0.0f ? float3(-stretched.y, stretched.x, 0.0f) / sqrt(flat) : float3(1.0f, 0.0f, 0.0f);
    float3 second = cross(stretched, first);
    float2 disk = sqrt(across) * float2(cos(around), sin(around));
    float seen = 0.5f * (1.0f + stretched.z);
    disk.y = (1.0f - seen) * sqrt(1.0f - disk.x * disk.x) + seen * disk.y;
    float3 facet = disk.x * first + disk.y * second
        + sqrt(max(0.0f, 1.0f - dot(disk, disk))) * stretched;
    facet = normalize(float3(a * facet.xy, max(facet.z, 1e-6f)));
    float spread = facet.z * facet.z * (a * a - 1.0f) + 1.0f;
    density = a * a / (Pi * spread * spread) / 4.0f;
    return reflect(-surface.toEye, facet.x * side + facet.y * other + facet.z * surface.normal);
}

// A way off a surface that would go into it, by a normal bent away from its triangle: back out of it.
float3 KeepOut(float3 way, float3 outward)
{
    return normalize(way - 2.0f * min(dot(way, outward), 0.0f) * outward);
}

// The way a path goes on off a surface: mirrored or scattered, by how much of each the surface sends back. What the
// path carries is taken times what is left of it, and what it meets next is no sharper than what it went by.
float3 GoOn(TracedSurface surface, inout Chance chance, inout float3 carried, inout float leastRough, out float density)
{
    SurfaceColors colors = surface.Colors();
    float likely = MostOf(colors.mirrored) / max(MostOf(colors.mirrored) + MostOf(colors.scattered), 1e-6f);
    float3 way;
    if (chance.Next() < likely)
    {
        carried *= colors.mirrored / likely;
        leastRough = max(leastRough, surface.rough);
        way = Mirrored(surface, chance, density);
    }
    else
    {
        carried *= colors.scattered / (1.0f - likely);
        leastRough = max(leastRough, LeastRoughScattered);
        way = Scattered(surface.normal, chance, density);
    }

    return KeepOut(way, surface.outward);
}

// The sky along a direction a path took with that density.
float3 SkyAlong(float3 way, float density)
{
    float3 direction = normalize(mul(float4(way, 0.0f), SkyFromWorld).xyz);
    return Sky.SampleLevel(environmentSampler, direction, CubeLevelOf(Sky, density)).rgb * SkyLight;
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

// The light that comes back along a ray, and 1 for the alpha; nothing at all where it passes everything, for what is
// drawn behind to show.
float4 LightAlong(RayDesc ray, inout Chance chance)
{
    float3 light = 0.0f;
    float3 carried = 1.0f;
    float leastRough = 0.0f;
    float density = Farthest;
    uint bounces = 0;
    bool isMet = false;
    for (uint i = 0; i < MostSurfaces; i++)
    {
        RayHit hit;
        if (!FindNearest(ray, hit))
        {
            light += isMet ? carried * SkyAlong(ray.Direction, density) : 0.0f;
            break;
        }

        if (IsCulled(hit, ray.Direction))
        {
            PassThrough(ray, hit);
            continue;
        }

        TracedSurface surface = SurfaceAt(hit, ray.Direction, leastRough);
        if (RayMeshes[hit.instance].isSeeThrough != 0 && chance.Next() >= surface.base.a)
        {
            PassThrough(ray, hit);
            continue;
        }

        isMet = true;
        TracedSurface lit = surface;
        lit.rough = leastRough < RoughOfMirror ? surface.rough : max(surface.rough, LeastRoughBlurred);
        light += carried * (surface.emission + LightOn(lit, chance));
        if (bounces == MostBounces)
        {
            break;
        }

        bounces++;
        ray.Origin = surface.position;
        ray.Direction = GoOn(surface, chance, carried, leastRough, density);
        ray.TMin = 0.0f;
        ray.TMax = Farthest;
        if (MostOf(carried) <= 1e-4f)
        {
            break;
        }
    }

    return isMet ? float4(light, 1.0f) : 0.0f;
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

// What the eye sees first along a ray: the nearest surface that hides all behind it, or the nearest of all where there
// is none.
struct FirstSurface
{
    RayHit hit;
    // How much of what is behind the scene it hides, with all that is seen through before it: 1 where nothing of it is
    // seen, else no more than MostOfPart.
    float covered;
};

// Hiding as much as this is hiding all; less is told from it by a target of half floats too.
static const float WholeCover = 0.999f;
static const float MostOfPart = 0.998f;

FirstSurface FirstAlong(RayDesc ray)
{
    FirstSurface first = (FirstSurface)0;
    float through = 1.0f;
    for (uint i = 0; i < MostSurfaces; i++)
    {
        RayHit hit;
        if (!FindNearest(ray, hit))
        {
            break;
        }

        if (!IsCulled(hit, ray.Direction))
        {
            // Alpha of 1 hides as much as a surface that is not seen through.
            float alpha = RayMeshes[hit.instance].isSeeThrough == 0
                ? 1.0f
                : saturate(AlphaAt(hit.instance, hit.triangle, hit.barycentrics));
            bool isWhole = alpha >= WholeCover;
            if (through == 1.0f)
            {
                first.hit = hit;
            }

            through *= isWhole ? 0.0f : 1.0f - alpha;
            // Nothing farther is seen: with those before it, this one hides it all.
            if (through <= 1.0f - WholeCover)
            {
                first.hit = hit;
                through = 0.0f;
                break;
            }
        }

        PassThrough(ray, hit);
    }

    first.covered = through > 0.0f ? min(1.0f - through, MostOfPart) : 1.0f;
    return first;
}

float DepthOf(RayHit hit)
{
    float4 at = OnScreen(float4(hit.position, 1.0f));
    return at.z / at.w;
}

struct FIRST_PIXEL
{
    float4 mean : SV_TARGET0;
    float depth : SV_TARGET1;
};

// The first frame's path, through the middle of the pixel, and the depth of what hides all behind it there: what is
// seen through hides nothing drawn after.
[shader("fragment")]
FIRST_PIXEL First_PS(FULLSCREEN_PIXEL input)
{
    RayDesc ray = RayThrough(input.position.xy);
    Chance chance = Chance::At(uint2(input.position.xy));
    FIRST_PIXEL output;
    output.mean = LightAlong(ray, chance);
    FirstSurface first = FirstAlong(ray);
    output.depth = first.covered >= WholeCover ? DepthOf(first.hit) : 0.0f;
    return output;
}

// A path of a frame after it, through any place in the pixel, into the mean of those before.
[shader("fragment")]
float4 Next_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    uint2 pixel = uint2(input.position.xy);
    Chance chance = Chance::At(pixel);
    float2 place = float2(pixel) + float2(chance.Next(), chance.Next());
    float4 mean = meshTextures[NonUniformResourceIndex(Mean)].Load(int3(pixel, 0));
    return lerp(mean, LightAlong(RayThrough(place), chance), 1.0f / (MeanFrames + 1.0f));
}

// From where a point is on the view to where it was in the previous frame, in pixels of the rays.
float2 MotionOf(float4 now, float4 previous)
{
    float2 view = ViewportRect.zw / PixelsPerRay;
    // A flat view shows nothing that lies infinitely far: it has no place there to come from.
    if (now.w <= 1e-6f)
    {
        return 0.0f;
    }

    // What was behind the eye was nowhere on the view, and nothing comes from farther than that: a target of half
    // floats would not hold it.
    float2 motion = (previous.xy / previous.w - now.xy / now.w) * 0.5f * view;
    return previous.w <= 1e-6f ? view * 2.0f : clamp(motion, view * -2.0f, view * 2.0f);
}

// The place where a ray met a copy, and the same place as it was in the previous frame.
void PlacesInWorld(RayHit hit, out float3 now, out float3 previous)
{
    PlacesOnMesh(hit, now, previous);
    now = mul(float4(now, 1.0f), Instances[hit.instance].world).xyz;
    previous = mul(float4(previous, 1.0f), PreviousWorlds[hit.instance]).xyz;
}

float2 MotionOf(RayHit hit)
{
    float3 now;
    float3 previous;
    PlacesInWorld(hit, now, previous);
    return MotionOf(mul(float4(now, 1.0f), viewProjection), mul(float4(previous, 1.0f), PreviousViewProjection));
}

struct GUIDED_PIXEL
{
    // a: how much of what is behind the scene is hidden.
    float4 light : SV_TARGET0;
    float depth : SV_TARGET1;
    float2 motion : SV_TARGET2;
    float4 diffuse : SV_TARGET3;
    float4 specular : SV_TARGET4;
    float4 normal : SV_TARGET5;
    float roughness : SV_TARGET6;
    // Of the surface itself, where motion is that of what it mirrors.
    float2 ownMotion : SV_TARGET7;
};

// The triangle a ray met, as it was in the previous frame: moved, turned, bent by a skeleton.
struct PreviousTriangle
{
    // Two sides of it now, and the way across them.
    float3 second;
    float3 third;
    float3 across;
    // What a normal's shares of those three go by in the previous frame.
    float3 bySecond;
    float3 byThird;
    float3 byAcross;
    // Along it in the previous frame, square to each other and of unit length.
    float3 along;
    float3 aside;
    // How much its smooth normal turns over a length along each.
    float3 bendAlong;
    float3 bendAside;

    float3 PreviousNormal(float3 normal)
    {
        float3 turned = dot(normal, second) * bySecond + dot(normal, third) * byThird
            + dot(normal, across) * byAcross;
        // None stays none.
        return turned / sqrt(max(dot(turned, turned), 1e-30f));
    }

    static PreviousTriangle Of(RayHit hit, float3 normal)
    {
        MeshInstance copy = Instances[hit.instance];
        float3x3 previousWorld = (float3x3)PreviousWorlds[hit.instance];
        float3 places[3];
        float3 previousPlaces[3];
        for (uint i = 0; i < 3; i++)
        {
            RayHit corner = hit;
            corner.barycentrics = float2(i == 1 ? 1.0f : 0.0f, i == 2 ? 1.0f : 0.0f);
            PlacesOnMesh(corner, places[i], previousPlaces[i]);
        }

        PreviousTriangle made;
        made.second = copy.Turned(places[1] - places[0]);
        made.third = copy.Turned(places[2] - places[0]);
        made.across = cross(made.second, made.third);
        float areaNow = max(length(made.across), 1e-30f);
        made.across /= areaNow;
        float3 second = mul(previousPlaces[1] - previousPlaces[0], previousWorld);
        float3 third = mul(previousPlaces[2] - previousPlaces[0], previousWorld);
        float3 across = cross(second, third);
        float area = max(length(across), 1e-30f);
        across /= area;
        made.bySecond = cross(third, across) / area;
        made.byThird = cross(across, second) / area;
        // Grown, it leans no more than it did.
        made.byAcross = across * sqrt(areaNow / area);
        float reach = max(length(second), 1e-30f);
        made.along = second / reach;
        made.aside = cross(across, made.along);

        RayCorners corners = CornersAt(hit.instance, hit.triangle, hit.barycentrics);
        float3 first = made.PreviousNormal(copy.TurnedNormal(ThreeAt(corners.first + NormalPlace)));
        float3 toSecond = made.PreviousNormal(copy.TurnedNormal(ThreeAt(corners.second + NormalPlace))) - first;
        float3 toThird = made.PreviousNormal(copy.TurnedNormal(ThreeAt(corners.third + NormalPlace))) - first;
        // Flat but for the last bits of its normals.
        if (dot(toSecond, toSecond) + dot(toThird, toThird) < 1e-12f)
        {
            toSecond = 0.0f;
            toThird = 0.0f;
        }

        float3 smooth = first + toSecond * corners.shares.y + toThird * corners.shares.z;
        // On the side it is met from, and as for a normal of unit length there.
        float scale = (dot(smooth, made.PreviousNormal(normal)) < 0.0f ? -1.0f : 1.0f) / max(length(smooth), 1e-3f);
        made.bendAlong = toSecond * (scale / reach);
        made.bendAside = (toThird * scale - made.bendAlong * dot(third, made.along)) * (reach / area);
        return made;
    }
};

// The way to the eye from a place in the previous frame: xyz is of unit length, w is one over how far the eye is, 0 in
// a flat view, whose way is the one nearer to toEye.
float4 PreviousWayToEye(float3 place, float3 toEye)
{
    // The eye is what the view has nowhere: it lies on both its middle planes and on the one through itself.
    float4 across = float4(PreviousViewProjection[0][0], PreviousViewProjection[1][0], PreviousViewProjection[2][0],
        PreviousViewProjection[3][0]);
    float4 down = float4(PreviousViewProjection[0][1], PreviousViewProjection[1][1], PreviousViewProjection[2][1],
        PreviousViewProjection[3][1]);
    float4 far = float4(PreviousViewProjection[0][3], PreviousViewProjection[1][3], PreviousViewProjection[2][3],
        PreviousViewProjection[3][3]);
    float whole = dot(across.xyz, cross(down.xyz, far.xyz));
    float3 way = -across.w * cross(down.xyz, far.xyz) - down.w * cross(far.xyz, across.xyz)
        - far.w * cross(across.xyz, down.xyz) - place * whole;
    float reach = max(length(way), 1e-30f);
    bool isTurned = whole == 0.0f ? dot(way, toEye) < 0.0f : whole < 0.0f;
    return float4(way * ((isTurned ? -1.0f : 1.0f) / reach), abs(whole) / reach);
}

// Tries to find where a surface showed the same as now.
static const uint MirrorTries = 3;

// From where a surface shows a thing to where it showed it in the previous frame, in pixels of the rays: there the way
// to the eye was mirrored into the way to the thing. What it shows lies at seen, or that way, if it is the sky.
float2 MotionInMirror(RayHit hit, float3 normal, float3 toEye, float3 seen, bool isSky)
{
    float3 place;
    float3 previousPlace;
    PlacesInWorld(hit, place, previousPlace);
    PreviousTriangle surface = PreviousTriangle::Of(hit, normal);
    float3 middle = surface.PreviousNormal(normal);
    float2 moved = 0.0f;
    for (uint i = 0; i < MirrorTries; i++)
    {
        float3 at = previousPlace + surface.along * moved.x + surface.aside * moved.y;
        float3 turned = middle + surface.bendAlong * moved.x + surface.bendAside * moved.y;
        float4 eye = PreviousWayToEye(at, toEye);
        float3 way = isSky ? seen : seen - at;
        float reach = max(length(way), 1e-6f);
        way /= reach;
        float nearness = isSky ? 0.0f : 1.0f / reach;
        // Both ways lean as much, one against the other. Told so, and not by the middle of the two, what all but
        // touches the surface is found as well.
        float eyeTurned = dot(eye.xyz, turned);
        float wayTurned = dot(way, turned);
        float3 between = eye.xyz * wayTurned + way * eyeTurned;
        float squared = max(dot(turned, turned), 1e-6f);
        float share = dot(between, turned) / squared;
        float3 along = surface.along - turned * (dot(surface.along, turned) / squared);
        float3 aside = surface.aside - turned * (dot(surface.aside, turned) / squared);
        // How that changes over a length along and aside.
        float straight = eye.w * wayTurned + nearness * eyeTurned;
        float3 byAlong = eye.xyz * (dot(way, surface.bendAlong) - dot(surface.along, turned) * nearness)
            + way * (dot(eye.xyz, surface.bendAlong) - dot(surface.along, turned) * eye.w)
            - surface.along * straight - surface.bendAlong * share;
        float3 byAside = eye.xyz * (dot(way, surface.bendAside) - dot(surface.aside, turned) * nearness)
            + way * (dot(eye.xyz, surface.bendAside) - dot(surface.aside, turned) * eye.w)
            - surface.aside * straight - surface.bendAside * share;
        float2 off = float2(dot(along, between), dot(aside, between));
        float2 first = float2(dot(along, byAlong), dot(along, byAside));
        float2 second = float2(dot(aside, byAlong), dot(aside, byAside));
        float whole = first.x * second.y - first.y * second.x;
        // Shows one thing all over it: as good as painted.
        if (abs(whole) <= 1e-5f * (abs(first.x * second.y) + abs(first.y * second.x)))
        {
            return MotionOf(hit);
        }

        moved -= float2(off.x * second.y - off.y * first.y, first.x * off.y - second.x * off.x) / whole;
    }

    float3 previous = previousPlace + surface.along * moved.x + surface.aside * moved.y;
    return MotionOf(mul(float4(place, 1.0f), viewProjection), mul(float4(previous, 1.0f), PreviousViewProjection));
}

// What a smooth surface shows of what is round it: clean, for a denoiser to keep the edges in the surface.
struct MirrorImage
{
    // How bright it is by its own color, before the surface takes its share.
    float3 color;
    float3 normal;
    float2 motion;
};

// The image of what is met along the way a surface mirrors the ray that met it at hit.
MirrorImage ImageIn(TracedSurface surface, RayHit hit, RayDesc ray)
{
    RayDesc on;
    on.Origin = surface.position;
    on.Direction = KeepOut(reflect(ray.Direction, surface.normal), surface.outward);
    on.TMin = 0.0f;
    on.TMax = Farthest;
    FirstSurface first = FirstAlong(on);
    bool isSky = first.covered <= 0.0f;
    float3 way = on.Direction;
    float3 previouslySeen = on.Direction;
    MirrorImage image;
    if (isSky)
    {
        image.color = SkyAlong(on.Direction, Farthest) * Exposure;
        image.normal = -ray.Direction;
    }
    else
    {
        TracedSurface seen = SurfaceAt(first.hit, on.Direction, 0.0f);
        SurfaceColors colors = seen.Colors();
        image.color = colors.scattered + colors.mirrored + seen.emission * Exposure;
        image.normal = reflect(seen.normal, surface.normal);
        float3 place;
        float3 previousPlace;
        PlacesInWorld(hit, place, previousPlace);
        float3 seenNow;
        PlacesInWorld(first.hit, seenNow, previouslySeen);
        way = seenNow - place;
        way = dot(way, way) > 0.0f ? normalize(way) : on.Direction;
    }

    // The normal that sends the ray just there: what stands still is told to.
    image.motion = MotionInMirror(hit, normalize(way - ray.Direction), -ray.Direction, previouslySeen, isSky);
    return image;
}

// The rays tried beside one that meets nothing, the nearest first: as far as a denoiser looks round a pixel.
static const uint BesideCount = 12;
static const float2 Beside[BesideCount] =
{
    float2(1, 0), float2(-1, 0), float2(0, 1), float2(0, -1), float2(3, 3), float2(-3, 3), float2(3, -3),
    float2(-3, -3), float2(4, 0), float2(-4, 0), float2(0, 4), float2(0, -4)
};
// As bright as a target of half floats holds.
static const float Brightest = 6e4f;

// A path, and the surface it met first without any noise. A ray that meets nothing beside the scene brings what the one
// next to it does: a denoiser is shown no edge between the scene and nothing, and the coverage draws it.
[shader("fragment")]
GUIDED_PIXEL Guided_PS(FULLSCREEN_PIXEL input)
{
    float2 place = input.position.xy + Jitter;
    RayDesc ray = RayThrough(place * PixelsPerRay);
    FirstSurface first = FirstAlong(ray);
    GUIDED_PIXEL output;
    output.light = float4(0.0f, 0.0f, 0.0f, first.covered);
    float4 way = float4(ray.Direction, 0.0f);
    for (uint i = 0; i < BesideCount && first.covered <= 0.0f; i++)
    {
        ray = RayThrough((place + Beside[i]) * PixelsPerRay);
        first = FirstAlong(ray);
    }

    if (first.covered <= 0.0f)
    {
        output.depth = 0.0f;
        output.motion = MotionOf(mul(way, viewProjection), mul(way, PreviousViewProjection));
        output.ownMotion = output.motion;
        output.diffuse = 0.0f;
        output.specular = 0.0f;
        output.normal = float4(-way.xyz, 0.0f);
        output.roughness = 1.0f;
        return output;
    }

    Chance chance = Chance::At(uint2(input.position.xy));
    // What passes everything brings nothing: made up for, as the coverage takes its share too.
    output.light.rgb = min(LightAlong(ray, chance).rgb * Exposure / max(first.covered, 0.01f), Brightest);
    output.depth = DepthOf(first.hit);
    output.motion = MotionOf(first.hit);
    output.ownMotion = output.motion;
    TracedSurface surface = SurfaceAt(first.hit, ray.Direction, 0.0f);
    SurfaceColors colors = surface.Colors();
    float3 diffuse = colors.scattered + surface.emission * Exposure;
    output.normal = float4(surface.normal, 0.0f);
    output.roughness = colors.rough;
    if (colors.rough < RoughOfImage)
    {
        MirrorImage image = ImageIn(surface, first.hit, ray);
        bool isMirror = MostOf(colors.mirrored) > MostOf(colors.scattered);
        colors.mirrored *= image.color;
        diffuse += colors.mirrored;
        if (isMirror)
        {
            output.normal = float4(image.normal, 0.0f);
            output.motion = image.motion;
        }
    }

    output.diffuse = float4(saturate(diffuse), 1.0f);
    output.specular = float4(saturate(colors.mirrored), 1.0f);
    return output;
}

// How bright a denoiser is to take what is lit in a picture for: brighter it blurs one bright thing into another,
// darker it takes shadows for noise.
static const float LitExposed = 1.2f;
// As many times brighter as it takes anything at most: what is dimmer is dark.
static const float MostExposed = 1e4f;
// The rays the light is measured by, across and down.
static const uint ExposedSpots = 64;

// How many times brighter a denoiser is to take the light the rays brought.
[shader("fragment")]
float Exposed_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    Texture2D light = meshTextures[NonUniformResourceIndex(TracedLight)];
    float sum = 0.0f;
    float squares = 0.0f;
    for (uint i = 0; i < ExposedSpots * ExposedSpots; i++)
    {
        float2 spot = (float2(i % ExposedSpots, i / ExposedSpots) + 0.5f) / ExposedSpots;
        float4 there = light.Load(int3(spot * float2(RayCount), 0));
        // A speck of light is no brighter than what is white.
        float bright = min(dot(there.rgb, float3(0.2126f, 0.7152f, 0.0722f)), 1.0f) * there.a;
        sum += bright;
        squares += bright * bright;
    }

    // The mean by light and not by pixels: what is dark, however much there is of it, makes the rest no brighter.
    return squares > 0.0f ? min(LitExposed * sum / squares, MostExposed) : 1.0f;
}

struct COVERED_PIXEL
{
    float coverage : SV_TARGET0;
    float depth : SV_TARGET1;
};

// The depth a ray left; without is what stands for it where it met nothing, or there is no such ray.
float DepthOfRay(int2 ray, float without)
{
    bool isRay = all(ray >= 0) && all(ray < int2(RayCount));
    return isRay && meshTextures[NonUniformResourceIndex(TracedLight)].Load(int3(ray, 0)).a >= WholeCover
        ? meshTextures[NonUniformResourceIndex(TracedDepth)].Load(int3(ray, 0)).r
        : without;
}

// How much the depth changes from one ray to the next that way, by the one of the two beside it that lies nearer:
// likely of the same surface.
float RiseOfDepth(int2 ray, int2 way, float here)
{
    float forth = DepthOfRay(ray + way, Farthest) - here;
    float back = here - DepthOfRay(ray - way, -Farthest);
    float rise = abs(forth) < abs(back) ? forth : back;
    return abs(rise) < 1.0f ? rise : 0.0f;
}

// The depth of what a ray met, at another place on the view: over a flat surface it changes evenly, so what lies right
// on one and is drawn after is hidden by it or not all over, and does not flicker. Where a wall stands on a floor the
// nearer of them is seen, which is no farther than between the four rays round the place.
float DepthBeside(int2 ray, float2 place)
{
    float here = DepthOfRay(ray, 0.0f);
    float2 away = place - (float2(ray) + 0.5f);
    float alone = here + away.x * RiseOfDepth(ray, int2(1, 0), here) + away.y * RiseOfDepth(ray, int2(0, 1), here);
    int2 side = int2(away.x < 0.0f ? -1 : 1, away.y < 0.0f ? -1 : 1);
    float across = DepthOfRay(ray + int2(side.x, 0), 0.0f);
    float down = DepthOfRay(ray + int2(0, side.y), 0.0f);
    float corner = DepthOfRay(ray + side, 0.0f);
    bool areAll = min(across, min(down, corner)) > 0.0f;
    float between = lerp(lerp(here, across, abs(away.x)), lerp(down, corner, abs(away.x)), abs(away.y));
    return areAll ? max(alone, between) : alone;
}

// How much of a pixel the scene covers, gathered over the frames from the rays that went through it, and its depth. The
// previous frame counts for no more and no less than the rays round the pixel tell now: what is gone leaves no trail.
[shader("fragment")]
COVERED_PIXEL Covered_PS(FULLSCREEN_PIXEL input)
{
    Texture2D light = meshTextures[NonUniformResourceIndex(TracedLight)];
    Texture2D depths = meshTextures[NonUniformResourceIndex(TracedDepth)];
    float2 place = input.position.xy / PixelsPerRay - Jitter;
    int2 nearest = int2(floor(place));
    float least = 1.0f;
    float most = 0.0f;
    float depth = 0.0f;
    float closest = -1.0f;
    float2 motion = 0.0f;
    for (int row = -1; row <= 1; row++)
    {
        for (int column = -1; column <= 1; column++)
        {
            int3 at = int3(clamp(nearest + int2(column, row), 0, int2(RayCount) - 1), 0);
            float covered = light.Load(at).a;
            float depthThere = depths.Load(at).r;
            least = min(least, covered);
            most = max(most, covered);
            // What is seen through hides nothing drawn after.
            depth = covered >= WholeCover ? max(depth, depthThere) : depth;
            if (depthThere > closest)
            {
                closest = depthThere;
                motion = meshTextures[NonUniformResourceIndex(TracedOwnMotion)].Load(at).xy;
            }
        }
    }

    int3 middle = int3(clamp(nearest, 0, int2(RayCount) - 1), 0);
    float here = light.Load(middle).a;
    float2 previousPlace = (input.position.xy / PixelsPerRay + motion) / float2(RayCount);
    COVERED_PIXEL output;
    if (HasPreviousCoverage != 0 && all(previousPlace >= 0.0f) && all(previousPlace <= 1.0f))
    {
        float gathered = meshTextures[NonUniformResourceIndex(PreviousCoverage)]
            .SampleLevel(environmentSampler, previousPlace, 0.0f).r;
        // The nearer the ray went to the pixel's middle, the more it tells of it.
        float2 away = (float2(nearest) + 0.5f - place) * PixelsPerRay;
        output.coverage = lerp(clamp(gathered, least, most), here, 0.2f * exp(-2.0f * dot(away, away)));
    }
    else
    {
        output.coverage = light.SampleLevel(environmentSampler, place / float2(RayCount), 0.0f).a;
    }

    output.depth = output.coverage < 0.5f ? 0.0f : here >= WholeCover ? DepthBeside(middle.xy, place) : depth;
    return output;
}

struct SHOWN_PIXEL
{
    float4 color : SV_TARGET;
    float depth : SV_DEPTH;
};

// Beyond the picture's edge, as on this side of it.
float3 CleanLoad(int2 pixel)
{
    Texture2D picture = meshTextures[NonUniformResourceIndex(Clean)];
    uint2 size;
    picture.GetDimensions(size.x, size.y);
    int2 last = int2(size) - 1;
    return picture.Load(int3(last - abs(last - abs(pixel)), 0)).rgb;
}

// The clean picture without the black pixels a denoiser leaves where something came from behind another: none is darker
// than all four beside it.
float3 CleanAt(int2 pixel)
{
    float3 beside = min(min(CleanLoad(pixel + int2(1, 0)), CleanLoad(pixel - int2(1, 0))),
        min(CleanLoad(pixel + int2(0, 1)), CleanLoad(pixel - int2(0, 1))));
    return max(max(CleanLoad(pixel), beside), 0.0f);
}

// The mean over the frame, or the clean picture until the mean is as clean, as much as it covers, with its depth.
[shader("fragment")]
SHOWN_PIXEL Show_PS(FULLSCREEN_PIXEL input)
{
    int3 pixel = int3(input.position.xy, 0);
    float4 mean = 0.0f;
    if (MeanShare > 0.0f)
    {
        mean = meshTextures[NonUniformResourceIndex(Mean)].Load(pixel);
    }

    if (MeanShare < 1.0f)
    {
        float covered = meshTextures[NonUniformResourceIndex(Coverage)].Load(pixel).r;
        float3 clean = CleanAt(pixel.xy) / CleanExposure;
        mean = lerp(float4(clean * covered, covered), mean, MeanShare);
    }

    SHOWN_PIXEL output;
    output.color = float4(ToTargetColorSpace(mean.rgb / max(mean.a, 1e-5f)) * mean.a, mean.a);
    output.depth = meshTextures[NonUniformResourceIndex(FirstDepth)].Load(pixel).r;
    return output;
}

technique RayTracing
{
    pass First
    {
        VertexShader = Fullscreen_VS;
        PixelShader = First_PS;
    }

    pass Next
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Next_PS;
    }

    pass Guided
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Guided_PS;
    }

    pass Exposed
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Exposed_PS;
    }

    pass Covered
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Covered_PS;
    }

    pass Show
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Show_PS;
    }
}
