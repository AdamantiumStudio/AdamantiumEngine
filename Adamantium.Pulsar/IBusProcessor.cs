namespace Adamantium.Pulsar;

/// <summary>Works on the sound of a bus, block by block, after what plays through it is mixed and before its volume:
/// set by <see cref="AudioEngine.SetProcessor"/>. One instance belongs to one bus: what it keeps from block to block is
/// that bus's sound.</summary>
public interface IBusProcessor
{
    /// <summary>Changes <paramref name="block"/> in place. Called on the output's own thread, every block - with silence
    /// where nothing played, so what it makes of its own goes on. While the bus waits it is turned down and then held;
    /// under another bus's solo, turned down. It must not wait or allocate here, nor call the engine: a late answer is
    /// heard as a gap, and the engine waits for this block. One that throws is taken off its bus, with silence for that
    /// block, and <see cref="AudioEngine.ProcessorProblem"/> says why.</summary>
    void Process(AudioBlock block);
}
