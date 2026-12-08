namespace Adamantium.Pulsar.Tests;

/// <summary>A bus processor that adds a value to every sample, and notes each block it is given.</summary>
internal sealed class Adding(float value, bool keeps = true) : IBusProcessor
{
    public List<long> Frames { get; } = [];

    public List<(int Channels, int Frames)> Shapes { get; } = [];

    public void Process(AudioBlock block)
    {
        if (keeps)
        {
            Frames.Add(block.Frame);
            Shapes.Add((block.Channels, block.Frames));
        }

        foreach (ref var sample in block.Samples)
        {
            sample += value;
        }
    }
}
