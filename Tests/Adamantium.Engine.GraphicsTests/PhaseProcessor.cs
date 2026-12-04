using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.ECS;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>Notes each phase it is run in; in the compute phase it submits empty work on its service's device.</summary>
internal sealed class PhaseProcessor(List<string> phases) : EntityProcessor<PhaseService>
{
    public int Computes { get; private set; }

    public ulong Submitted { get; private set; }

    public override void Update(AppTime appTime) => phases.Add("update");

    public override void Compute(AppTime appTime)
    {
        Computes++;
        phases.Add("compute");
        Submitted = AssociatedService.GraphicsDevice.SubmitCompute(() => { });
    }
}
