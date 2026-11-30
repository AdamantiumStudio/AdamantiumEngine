namespace Adamantium.Pulsar.Live;

/// <summary>A station answered with what is not played - AAC, a list of other addresses: connecting again sends the
/// same. Outside the engine it is said as an <see cref="InvalidDataException"/>.</summary>
internal sealed class StationRefusedException(AudioPlaybackProblem problem, string message) : Exception(message)
{
    public AudioPlaybackProblem Problem { get; } = problem;
}
