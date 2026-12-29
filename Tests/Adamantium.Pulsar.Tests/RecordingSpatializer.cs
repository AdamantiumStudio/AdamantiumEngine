using Vector3F = Adamantium.Mathematics.Vector3<float>;

namespace Adamantium.Pulsar.Tests;

/// <summary>Keeps what it is given, and plays a voice once on the left and twice as loud on the right.</summary>
internal sealed class RecordingSpatializer : ISpatializer
{
    public List<float[]> Samples { get; } = [];

    public List<int> Voices { get; } = [];

    public List<bool> Firsts { get; } = [];

    public List<Vector3F> Directions { get; } = [];

    public List<float> Distances { get; } = [];

    public List<float> Occlusions { get; } = [];

    public string Problem { get; set; }

    public void Process(SpatialBlock block)
    {
        if (Problem != null)
        {
            block.Output.Fill(7);
            throw new InvalidOperationException(Problem);
        }

        Samples.Add(block.Samples.ToArray());
        Voices.Add(block.Voice);
        Firsts.Add(block.IsFirst);
        Directions.Add(block.Direction);
        Distances.Add(block.Distance);
        Occlusions.Add(block.Occlusion);
        for (var frame = 0; frame < block.Samples.Length; frame++)
        {
            block.Output[frame * 2] = block.Samples[frame];
            block.Output[frame * 2 + 1] = block.Samples[frame] * 2;
        }
    }
}
