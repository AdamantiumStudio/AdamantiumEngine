using Adamantium.Pulsar;

namespace Adamantium.EngineTests;

/// <summary>A silent spatializer that remembers how much of the last voice's way was closed.</summary>
internal sealed class OcclusionRecordingSpatializer : ISpatializer
{
    public float Last { get; private set; } = -1;

    public void Process(SpatialBlock block) => Last = block.Occlusion;
}
