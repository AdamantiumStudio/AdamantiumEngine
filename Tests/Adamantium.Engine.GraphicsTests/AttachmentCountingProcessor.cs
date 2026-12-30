using System;
using Adamantium.Core;
using Adamantium.ECS;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A processor that counts what is done with it and does what a test asks as it is updated.</summary>
internal sealed class AttachmentCountingProcessor(int order = 0, bool allowsMultiple = true)
    : EntityProcessor<EntityService>
{
    public override int Order => order;

    public override bool AllowsMultiple => allowsMultiple;

    public AttachmentCountingProcessor Helper { get; init; }

    public Action Updating { get; set; }

    public int Attached { get; private set; }

    public int Detached { get; private set; }

    public int Updates { get; private set; }

    public override void Update(AppTime appTime)
    {
        Updates++;
        Updating?.Invoke();
    }

    protected override void OnAttached()
    {
        Attached++;
        AssociatedService.AttachProcessor(Helper);
    }

    protected override void OnDetached()
    {
        Detached++;
        AssociatedService.DetachProcessor(Helper);
    }
}
