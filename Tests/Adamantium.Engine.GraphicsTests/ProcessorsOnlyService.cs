using Adamantium.ECS;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>An update service that does nothing but run its processors.</summary>
internal sealed class ProcessorsOnlyService(EntityWorld world) : EntityService(world)
{
    public override bool IsUpdateService => true;

    public override bool IsRenderingService => false;

    public override EntityServiceType ServiceType => EntityServiceType.Update;
}
