using System;
using Adamantium.Core;
using Adamantium.ECS;

namespace Adamantium.EngineTests;

/// <summary>A compute service whose compute phase fails every frame; put to sleep for it, or not.</summary>
public sealed class FailingComputeService(EntityWorld world, bool sleepsWhenItFails) : EntityService(world)
{
    public override bool IsUpdateService => true;

    public override bool IsRenderingService => false;

    public override bool IsComputeService => true;

    public override bool SleepsWhenUpdateFails => sleepsWhenItFails;

    public override EntityServiceType ServiceType => EntityServiceType.Update;

    public override void Compute(AppTime appTime) => throw new InvalidOperationException("The compute's own mistake");
}
