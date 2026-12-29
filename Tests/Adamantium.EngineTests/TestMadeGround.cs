using Adamantium.ECS.Components;

namespace Adamantium.EngineTests;

/// <summary>Ground whose being there a test says.</summary>
internal sealed class TestMadeGround : ActivatableComponent, IMadeGround
{
    public bool IsGroundReady { get; set; } = true;
}
