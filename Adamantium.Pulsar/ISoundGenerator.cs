namespace Adamantium.Pulsar;

/// <summary>What makes the samples of one voice of a <see cref="GeneratedSound"/>, block by block. Disposed once its voice
/// is done, or its engine disposed, on a thread that plays or stops voices - never the output's, and never while it is
/// asked for a block.</summary>
public interface ISoundGenerator : IDisposable
{
    /// <summary>Fills <paramref name="block"/>, silent when given, with the voice's next samples, in the sound's channels;
    /// its <see cref="AudioBlock.Frame"/> is the engine's frame they are played at. Called on the output's own thread for
    /// every block the voice plays, heard or not - the block a pause fades out in too, then not while it is paused. It
    /// must not wait or allocate here, nor call
    /// the engine. Returns false once its sound has ended: the voice plays this block and ends. One that throws ends its
    /// voice, with silence for that block, and <see cref="AudioEngine.ProcessorProblem"/> says why.</summary>
    bool Generate(AudioBlock block);
}
