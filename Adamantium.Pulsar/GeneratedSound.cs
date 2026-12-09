namespace Adamantium.Pulsar;

/// <summary>A sound made as it plays, not read: each voice of it has a generator of its own (<see cref="Start"/>), whose
/// samples it plays at the engine's sample rate, placed in space, panned and turned up or down as any voice. It sounds
/// as its generator makes it: a voice's pitch, start and loop are not of it, nor the Doppler shift of one in space; it
/// is not played at another speed. It goes on until its generator ends it, or the voice is stopped.</summary>
public abstract class GeneratedSound : Sound
{
    /// <param name="format">What its generators make: at the engine's sample rate, that of <see cref="AudioFormat.Default"/>.
    /// </param>
    /// <exception cref="ArgumentException">The format is of another sample rate.</exception>
    protected GeneratedSound(AudioFormat format)
        : base(format, MostFrames, null)
    {
        if (format.SampleRate != AudioFormat.Default.SampleRate)
        {
            throw new ArgumentException(
                $"A generated sound is made at {AudioFormat.Default.SampleRate} Hz, not {format.SampleRate}.", nameof(format));
        }
    }

    /// <summary>A voice of it is played on <paramref name="engine"/>: what makes its samples, one of its own. Called on
    /// the thread that plays the voice, under the engine's lock - the engine's other calls wait for it, so it is kept
    /// short -, only where the engine has a voice to spare; what it throws, the play throws, and no voice plays.</summary>
    protected internal abstract ISoundGenerator Start(AudioEngine engine);
}
