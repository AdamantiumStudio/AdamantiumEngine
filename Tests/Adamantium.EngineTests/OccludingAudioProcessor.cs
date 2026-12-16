using Adamantium.ECS;
using Adamantium.ECS.Audio;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;

namespace Adamantium.EngineTests;

/// <summary>An audio processor that says how much of every source's way is closed, as told, and who it was heard by.</summary>
internal sealed class OccludingAudioProcessor : AudioProcessor
{
    public float Occlusion { get; set; }

    public Entity HeardBy { get; private set; }

    public WorldPosition AskedOf { get; private set; }

    protected override float OcclusionOf(AudioSource source, WorldPosition position)
    {
        HeardBy = ListenerEntity;
        AskedOf = position;
        return Occlusion;
    }
}
