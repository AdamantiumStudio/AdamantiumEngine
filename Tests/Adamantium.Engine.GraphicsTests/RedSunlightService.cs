extern alias engine;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using engine::Adamantium.Engine.EntityServices;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A filter that lets all of a sun's red through and a fifth of its green and blue.</summary>
internal sealed class RedSunlightService(EntityWorld world) : EntityService(world), ISunlightFilter
{
    public int Asked { get; private set; }

    public override bool IsUpdateService => true;

    public override bool IsRenderingService => false;

    public override EntityServiceType ServiceType => EntityServiceType.Update;

    public Sunlight Reaching(Scene scene, Camera camera, Light light, Sunlight sunlight)
    {
        Asked++;
        return sunlight with { Color = sunlight.Color * new Vector3F(1, 0.2f, 0.2f) };
    }
}
