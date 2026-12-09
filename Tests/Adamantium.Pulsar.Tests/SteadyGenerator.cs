namespace Adamantium.Pulsar.Tests;

/// <summary>Makes every sample <c>value</c>, notes the frames of the blocks it is asked for, and ends after
/// <c>blocks</c> blocks - or never, for none - or throws, if told to.</summary>
internal sealed class SteadyGenerator(float value, int blocks = 0, bool throws = false) : ISoundGenerator
{
    public const string Message = "out of the generator";

    public List<long> Frames { get; } = [];

    public bool IsDisposed { get; private set; }

    public bool Generate(AudioBlock block)
    {
        if (throws)
        {
            throw new InvalidOperationException(Message);
        }

        Frames.Add(block.Frame);
        block.Samples.Fill(value);
        return blocks == 0 || Frames.Count < blocks;
    }

    public void Dispose() => IsDisposed = true;
}
