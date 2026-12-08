namespace Adamantium.Pulsar.Tests;

/// <summary>A bus processor that changes nothing and notes the bus's sound as it is heard - each block's samples at the
/// gain it is given -, by the engine's frame.</summary>
internal sealed class Listening : IBusProcessor
{
    public Dictionary<long, float> Heard { get; } = [];

    public void Process(AudioBlock block)
    {
        for (var frame = 0; frame < block.Frames; frame++)
        {
            Heard[block.Frame + frame] = block.Samples[frame * block.Channels] * block.GainAt(frame);
        }
    }
}
