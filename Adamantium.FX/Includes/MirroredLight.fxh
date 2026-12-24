// What a smooth surface mirrors, as rays find it: the copies they meet lit as the lit passes light them, with sharp
// shadows, and the environment map where they meet nothing or meet a mirror again. Included after TracedLighting.fxh.

// As many lights of a view as cast shadows in it at once, and as many as cast them on one place in a mirror: more shine
// there with none.
static const uint MostShadows = 32;

// Surfaces from that roughness on mirror the environment map alone; 0 where none is to be mirrored by rays.
float RoughestMirror;

// How much of what a surface mirrors is what rays find, less towards the roughest.
float ShareOfRays(float rough)
{
    return RoughestMirror > 0.0f ? 1.0f - smoothstep(0.7f * RoughestMirror, RoughestMirror, rough) : 0.0f;
}

// The light of the scene's lights on a surface met anywhere, in view space at a place. In the view its cluster's lights
// are all there are; out of it any may reach there.
float3 DirectLightOn<T : ILightResponse>(T response, TracedSurface surface, float3 inView)
{
    float4 onScreen = OnScreen(float4(surface.position, 1.0f));
    bool isInView = inView.z > 0.0f && inView.z < ClusterDepth.y && all(abs(onScreen.xy) < onScreen.w);
    float2 pixel = (onScreen.xy / onScreen.w * 0.5f + 0.5f) * ViewportRect.zw + ViewportRect.xy;
    uint cluster = isInView ? ClusterAt(pixel, inView.z) : 0;
    uint count = isInView ? LightsOf(cluster) : LightCount;
    float3 lit = 0.0f;
    uint raysSent = 0;
    for (uint i = 0; i < count; i++)
    {
        ClusterLight light = Lights[i];
        if (isInView)
        {
            light = LightOf(cluster, i);
        }

        LightReach reach = light.ReachAt(inView);
        float3 given = response.Respond(reach.toLight, reach.radiance);
        if (MostOf(given) <= 0.0f)
        {
            continue;
        }

        if (light.shadowNumber != 0 && raysSent < MostShadows)
        {
            raysSent++;
            float3 toLight = mul(float4(reach.toLight, 0.0f), WorldFromView).xyz;
            given *= ShareAlong(RayToLight(light, surface.position, inView, toLight, 0.0f), surface.outward);
        }

        lit += given;
    }

    return lit;
}

// The light a surface sends back along the ray that met it, in linear light, as the lit passes draw it.
float3 LightFrom(TracedSurface surface)
{
    float3 inView = mul(float4(surface.position, 1.0f), view).xyz;
    float3 n = mul(float4(surface.normal, 0.0f), view).xyz;
    float3 toEye = mul(float4(surface.toEye, 0.0f), view).xyz;
    if (surface.isPhysical)
    {
        CookTorrance physical = surface.Physical();
        physical.n = n;
        physical.toEye = toEye;
        return surface.emission + EnvironmentLight(physical, inView, surface.occlusion)
            + DirectLightOn(physical, surface, inView);
    }

    BlinnPhong simple;
    simple.surface = ToTargetColorSpace(surface.base.rgb);
    simple.n = n;
    simple.toEye = toEye;
    return FromTargetColorSpace(simple.surface * Ambient + DirectLightOn(simple, surface, inView) + surface.emission);
}

// The light that comes back along a mirrored ray from a place, a surface of that roughness at a depth of the view.
float3 LightMirrored(float3 position, float3 way, float3 inView, float rough)
{
    RayDesc ray;
    ray.Origin = position;
    ray.Direction = way;
    ray.TMin = 0.0f;
    ray.TMax = Farthest;
    float3 light = 0.0f;
    float through = 1.0f;
    for (uint i = 0; i < MostSurfaces; i++)
    {
        RayHit hit;
        if (!FindNearest(ray, hit))
        {
            break;
        }

        if (!IsCulled(hit, way))
        {
            TracedSurface met = SurfaceAt(hit, way, 0.0f, PixelAcross(inView.z + hit.distance));
            float share = RayMeshes[hit.instance].isSeeThrough == 0 ? 1.0f : saturate(met.base.a);
            light += through * share * LightFrom(met);
            through *= 1.0f - share;
            if (through <= 1e-3f)
            {
                return light;
            }
        }

        PassThrough(ray, hit);
    }

    return light + through * EnvironmentSpecular(mul(float4(way, 0.0f), view).xyz, inView, rough);
}
