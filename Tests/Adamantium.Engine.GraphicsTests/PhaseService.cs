using System.Collections.Generic;
using Adamantium.ECS;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>An update service, a compute one or not, with a processor noting the phases it is run in.</summary>
internal sealed class PhaseService : EntityService
{
    private readonly bool _computes;

    public PhaseService(EntityWorld world, bool computes, List<string> phases) : base(world)
    {
        _computes = computes;
        AttachProcessor(new PhaseProcessor(phases));
    }

    public override bool IsUpdateService => true;

    public override bool IsRenderingService => false;

    public override bool IsComputeService => _computes;

    public override EntityServiceType ServiceType => EntityServiceType.Update;
}
