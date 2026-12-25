namespace Adamantium.Apple.Foundation;

/// <summary>Why <see cref="CFRunLoop.RunInMode"/> came back (CFRunLoopRunResult).</summary>
public enum CFRunLoopResult
{
    /// <summary>The mode has nothing to wait for.</summary>
    Finished = 1,

    /// <summary>The loop was told to stop.</summary>
    Stopped = 2,

    /// <summary>The time passed.</summary>
    TimedOut = 3,

    /// <summary>Something came and was handled.</summary>
    HandledSource = 4
}
