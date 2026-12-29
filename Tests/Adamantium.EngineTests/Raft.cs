using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;

namespace Adamantium.EngineTests;

/// <summary>A component whose one size of old became two.</summary>
public sealed class Raft : Component
{
    [SavedAs("Size")]
    public float Width { get; set; } = 1;

    [SavedAs("Size")]
    public float Length { get; set; } = 1;

    public float Draft { get; set; } = 1;
}
