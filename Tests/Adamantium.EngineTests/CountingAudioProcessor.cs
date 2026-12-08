using System;
using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Audio;

namespace Adamantium.EngineTests;

/// <summary>An audio processor derived from the engine's: it says what it was told of the game, in order, and whether the
/// engine was there each time; told to, it fails to start - before taking the game, or once it took it - or to pause.
/// </summary>
internal sealed class CountingAudioProcessor : AudioProcessor, IGameProcessor
{
    public List<string> Told { get; } = [];

    public bool HadTheEngineEachTime { get; private set; } = true;

    public bool FailsToStart { get; set; }

    public bool FailsOnStarted { get; set; }

    public bool FailsToPause { get; set; }

    void IGameProcessor.Start(Scene scene)
    {
        if (FailsToStart)
            throw new InvalidOperationException("An audio processor's own mistake at the start");

        Start(scene);
    }

    void IGameProcessor.Pause()
    {
        Tell("pause");
        if (FailsToPause)
            throw new InvalidOperationException("An audio processor's own mistake on pause");
    }

    void IGameProcessor.Resume() => Tell("resume");

    protected override void OnStarted()
    {
        if (FailsOnStarted)
            throw new InvalidOperationException("An audio processor's own mistake once started");

        Tell("start");
    }

    protected override void OnFrame() => Tell("frame");

    protected override void OnStopped() => Tell("stop");

    private void Tell(string what)
    {
        Told.Add(what);
        HadTheEngineEachTime &= Engine != null && Scene != null;
    }
}
