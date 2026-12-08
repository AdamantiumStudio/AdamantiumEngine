using Adamantium.ECS.Audio;

namespace Adamantium.EngineTests;

/// <summary>A main processor of a game's sound derived from the engine's: it counts its hooks, and whether the engine was
/// there for each.</summary>
internal sealed class CountingAudioProcessor : AudioProcessor
{
    public int Starts { get; private set; }

    public int Frames { get; private set; }

    public int Stops { get; private set; }

    public bool HadTheEngineEachTime { get; private set; } = true;

    protected override void OnStarted() => Count(() => Starts++);

    protected override void OnFrame() => Count(() => Frames++);

    protected override void OnStopped() => Count(() => Stops++);

    private void Count(System.Action count)
    {
        count();
        HadTheEngineEachTime &= Engine != null && Scene != null;
    }
}
