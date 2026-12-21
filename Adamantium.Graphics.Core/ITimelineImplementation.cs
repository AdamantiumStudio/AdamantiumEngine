using System;

namespace Adamantium.Graphics.Core;

/// <summary>A timeline semaphore on its graphics device: what the backend makes for it.</summary>
public interface ITimelineImplementation : IDisposable
{
    ulong Value { get; }
}
