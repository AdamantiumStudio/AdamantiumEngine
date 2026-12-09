namespace Adamantium.Pulsar.Tests;

/// <summary>A generated sound whose voices each get a generator it makes - noted, in the order started -, or whose start
/// throws.</summary>
internal sealed class MadeSound(Func<SteadyGenerator> make, bool startThrows = false, int sampleRate = 48000)
    : GeneratedSound(new AudioFormat(sampleRate, 2))
{
    public const string Message = "out of the start";

    public List<SteadyGenerator> Started { get; } = [];

    // The tests see the engine's internals, so the override says them too.
    protected internal override ISoundGenerator Start(AudioEngine engine)
    {
        if (startThrows)
        {
            throw new InvalidOperationException(Message);
        }

        var generator = make();
        Started.Add(generator);
        return generator;
    }
}
