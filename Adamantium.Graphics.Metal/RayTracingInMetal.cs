using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Metal;

/// <summary>What rays are traced through as Metal has it: a Metal device makes all of it by
/// <see cref="MetalGraphicsDevice"/>.</summary>
internal static class RayTracingInMetal
{
    extension(RayTracingGeometry geometry)
    {
        public MetalRayTracingGeometryImplementation Metal =>
            (MetalRayTracingGeometryImplementation)geometry.Implementation;
    }

    extension(RayTracingScene scene)
    {
        public MetalRayTracingSceneImplementation Metal => (MetalRayTracingSceneImplementation)scene.Implementation;
    }
}
