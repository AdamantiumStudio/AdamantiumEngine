namespace Adamantium.Pulsar;

/// <summary>A block of one voice in space: its samples as loud as heard with its way open, its place in the listener's axes, how much of that way is closed, its output of two channels.</summary>
public readonly ref struct SpatialBlock
{
    internal SpatialBlock(ReadOnlySpan<float> samples, Span<float> output, int voice, bool isFirst, Vector3F direction,
        float distance, float occlusion)
    {
        Occlusion = occlusion;
        Samples = samples;
        Output = output;
        Voice = voice;
        IsFirst = isFirst;
        Direction = direction;
        Distance = distance;
    }

    public ReadOnlySpan<float> Samples { get; }

    public Span<float> Output { get; }

    public int Voice { get; }

    public bool IsFirst { get; }

    public Vector3F Direction { get; }

    public float Distance { get; }

    public float Occlusion { get; }
}
