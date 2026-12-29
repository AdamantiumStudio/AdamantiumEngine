using Adamantium.ECS.Components;

namespace Adamantium.EngineTests;

/// <summary>A body so big that it pulls others, its sizes set by a test.</summary>
internal sealed class TestGravitySource : ActivatableComponent, IGravitySource
{
    public float SurfaceGravity { get; set; } = 9.81f;

    public double SurfaceRadius { get; set; } = 1000;

    public double GravityReach { get; set; } = 3000;

    public bool IsGroundReady { get; set; } = true;
}
