using System.Collections.Concurrent;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Remote;

namespace Adamantium.UniverseHost.Tests;

/// <summary>A viewer that keeps what the host tells it, for a test to wait on.</summary>
public sealed class WatchingViewer : IUniverseViewer
{
    private long _lastFrame;

    public BlockingCollection<RemoteHello> Hellos { get; } = new();

    public BlockingCollection<RemoteSurface> Surfaces { get; } = new();

    public ManualResetEventSlim Ended { get; } = new();

    /// <summary>The cursor and pointer notices, one line each, in order.</summary>
    public BlockingCollection<string> Calls { get; } = new();

    /// <summary>The newest frame the host told of.</summary>
    public ulong LastFrame => (ulong)Interlocked.Read(ref _lastFrame);

    public void Greet(RemoteHello hello) => Hellos.Add(hello);

    public void ShowSurface(RemoteSurface surface) => Surfaces.Add(surface);

    public void ShowFrame(ulong frame) => Interlocked.Exchange(ref _lastFrame, (long)frame);

    public void EndUniverse() => Ended.Set();

    public void ShowCursor(OutputCursor cursor) => Calls.Add($"ShowCursor {cursor}");

    public void HoldPointer(bool hold, Vector2<float> origin) =>
        Calls.Add(FormattableString.Invariant($"HoldPointer {hold} at {origin.X},{origin.Y}"));

    public void ShowInputMethodCaret(Rectangle<float> caret) =>
        Calls.Add(FormattableString.Invariant($"ShowInputMethodCaret {caret.X},{caret.Y} {caret.Width}x{caret.Height}"));

    public void EnableInputMethod(bool enabled) => Calls.Add($"EnableInputMethod {enabled}");
}
