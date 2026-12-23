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

// The way a path goes on off a surface: mirrored or scattered, by how much of each the surface sends back. What the
// path carries is taken times what is left of it, and what it meets next is no sharper than what it went by.
float3 GoOn(TracedSurface surface, inout Chance chance, inout float3 carried, inout float leastRough, out float density)
{
    float3 mirrored = 0.0f;
    float3 scattered = surface.base.rgb;
    if (surface.isPhysical)
    {
        CookTorrance physical = surface.Physical();
        mirrored = MirroredShare(physical);
        scattered = DiffuseShare(physical, mirrored);
    }

    float likely = MostOf(mirrored) / max(MostOf(mirrored) + MostOf(scattered), 1e-6f);
    float3 way;
    if (chance.Next() < likely)
    {
        carried *= mirrored / likely;
        leastRough = max(leastRough, surface.rough);
        way = Mirrored(surface, chance, density);
    }
    else
    {
        carried *= scattered / (1.0f - likely);
        leastRough = max(leastRough, LeastRoughScattered);
        way = Scattered(surface.normal, chance, density);
    }

    // Into the surface, by a normal bent away from its triangle: back out of it.
    float into = min(dot(way, surface.outward), 0.0f);
    return normalize(way - 2.0f * into * surface.outward);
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

// The depth the usual passes would leave there: of the nearest surface not seen through; the farthest where there is
// none.
float DepthAlong(RayDesc ray)
{
    for (uint i = 0; i < MostSurfaces; i++)
    {
        RayHit hit;
        if (!FindNearest(ray, hit))
        {
            break;
        }

        if (!IsCulled(hit, ray.Direction) && RayMeshes[hit.instance].isSeeThrough == 0)
        {
            float4 at = OnScreen(float4(hit.position, 1.0f));
            return at.z / at.w;
        }

        PassThrough(ray, hit);
    }

    return 0.0f;
}

struct FIRST_PIXEL
{
    float4 mean : SV_TARGET0;
    float depth : SV_TARGET1;
};

// The first frame's path, through the middle of the pixel, and the depth there.
[shader("fragment")]
FIRST_PIXEL First_PS(FULLSCREEN_PIXEL input)
{
    RayDesc ray = RayThrough(input.position.xy);
    Chance chance = Chance::At(uint2(input.position.xy));
    FIRST_PIXEL output;
    output.mean = LightAlong(ray, chance);
    output.depth = DepthAlong(ray);
    return output;
}

// A path of a frame after it, through any place in the pixel, into the mean of those before.
[shader("fragment")]
float4 Next_PS(FULLSCREEN_PIXEL input) : SV_TARGET
{
    uint2 pixel = uint2(input.position.xy);
    Chance chance = Chance::At(pixel);
    float2 place = float2(pixel) + float2(chance.Next(), chance.Next());
    float4 before = meshTextures[NonUniformResourceIndex(Mean)].Load(int3(pixel, 0));
    return lerp(before, LightAlong(RayThrough(place), chance), 1.0f / (MeanFrames + 1.0f));
}

struct SHOWN_PIXEL
{
    float4 color : SV_TARGET;
    float depth : SV_DEPTH;
};

// The mean over the frame, as much as it covers it, with its depth.
[shader("fragment")]
SHOWN_PIXEL Show_PS(FULLSCREEN_PIXEL input)
{
    int3 pixel = int3(input.position.xy, 0);
    float4 mean = meshTextures[NonUniformResourceIndex(Mean)].Load(pixel);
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

    pass Show
    {
        VertexShader = Fullscreen_VS;
        PixelShader = Show_PS;
    }
}
