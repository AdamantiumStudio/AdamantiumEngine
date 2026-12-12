using Adamantium.ECS;

namespace Adamantium.EngineTests;

/// <summary>A processor of any service that says whether it was detached; as many as wanted may be attached to one.
/// </summary>
internal sealed class DetachTellingProcessor : EntityProcessor<EntityService>
{
    public bool Detached { get; private set; }

    public override bool AllowsMultiple => true;

    protected override void OnDetached()
    {
        Detached = true;
        base.OnDetached();
    }
}
