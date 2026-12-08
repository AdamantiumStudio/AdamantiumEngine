using System;
using Adamantium.Core;
using Adamantium.ECS;

namespace Adamantium.EngineTests;

/// <summary>A game service of the tests' code kept awake while the game is paused, as a pause menu's: it counts the
/// frames it is run while paused, and, told to, fails on one.</summary>
public sealed class PauseMenuService : GameService
{
    private bool _paused;

    public PauseMenuService(EntityWorld world) : base(world)
    {
    }

    public override bool UpdatesWhilePaused => true;

    public int Pauses { get; private set; }

    public int PausedFrames { get; private set; }

    /// <summary>Whether it fails on a frame while paused.</summary>
    public bool FailsWhilePaused { get; set; }

    protected override void OnPause()
    {
        Pauses++;
        _paused = true;
    }

    protected override void OnResume() => _paused = false;

    protected override void OnStop() => _paused = false;

    public override void Update(AppTime appTime)
    {
        if (!_paused)
            return;

        PausedFrames++;
        if (FailsWhilePaused)
            throw new InvalidOperationException("A pause menu's own mistake");
    }
}
