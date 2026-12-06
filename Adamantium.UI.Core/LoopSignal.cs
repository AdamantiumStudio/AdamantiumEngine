using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;
using System.Threading.Channels;

namespace Adamantium.UI.Core;

/// <summary>The update loop's single channel, shared with the dispatcher: posted actions and deduplicated wake tokens. The
/// loop blocks on it between frames, so an idle window costs nothing; animations are paced by frames instead.</summary>
public static class LoopSignal
{
    // Single reader: the loop thread. Unbounded: a posted action must never be dropped.
    private static readonly Channel<Action> Pipe =
        Channel.CreateUnbounded<Action>(new UnboundedChannelOptions { SingleReader = true });

    /// <summary>The "there is work" token. Carries no action - reading it IS the wake.</summary>
    private static readonly Action WakeToken = static () => { };

    private static int _wakePending;   // 0/1 - at most one wake token is ever queued at a time

    private static readonly ConcurrentQueue<Action> BetweenFrames = new();
    private static readonly ManualResetEventSlim BetweenFramesArrived = new(false, 0);

    private static int _posted;
    private static long _requests;
    private static long _frameRequests;

    private static int _loopThread;
    private static int _claimed;

    // The wait a sleep timed out on, kept for the next one: a new wait on the single-reader pipe cancels the one before,
    // which throws on the thread pool every time the loop idles. Only the loop thread sleeps.
    private static System.Threading.Tasks.Task<bool> _sleep;

    /// <summary>Whether the calling thread is the one running the loop - the one that last ran <see cref="Drain"/>.
    /// </summary>
    public static bool IsLoopThread => Environment.CurrentManagedThreadId == Volatile.Read(ref _loopThread);

    /// <summary>Whether an application's loop has claimed this channel (<see cref="Claim"/>): what runs by a timer goes to
    /// it from then on.</summary>
    public static bool IsClaimed => Volatile.Read(ref _claimed) != 0;

    /// <summary>Makes the calling thread the application's loop - before it runs its first frame.</summary>
    public static void Claim()
    {
        Volatile.Write(ref _loopThread, Environment.CurrentManagedThreadId);
        Volatile.Write(ref _claimed, 1);
    }

    internal static void Unclaim() => Volatile.Write(ref _claimed, 0);

    /// <summary>True while a posted action waits for the loop.</summary>
    public static bool HasPostedWork => Volatile.Read(ref _posted) > 0;

    /// <summary>How many times the loop has been asked for a frame or handed work so far; a number that moved since a
    /// moment means something asked after it.</summary>
    public static long Requests => Interlocked.Read(ref _requests);

    /// <summary>How many times a frame was asked for by <see cref="Request"/>; posted work does not count.</summary>
    public static long FrameRequests => Interlocked.Read(ref _frameRequests);

    /// <summary>Runs work on the loop thread, which owns the trees: at once there, or where no loop runs yet; queued to it
    /// from any other thread (<see cref="Post"/>).</summary>
    public static void RunOnLoop(Action action)
    {
        if (IsClaimed && !IsLoopThread)
        {
            Post(action);
            return;
        }

        action();
    }

    /// <summary>Queues work to run on the loop thread (drained at the start of the next frame). Its arrival is itself a wake.</summary>
    public static void Post(Action action)
    {
        Interlocked.Increment(ref _requests);
        Interlocked.Increment(ref _posted);
        if (!Pipe.Writer.TryWrite(action))
        {
            Interlocked.Decrement(ref _posted);
        }
    }

    /// <summary>Queues work another thread is waiting on - a question from an accessibility client: it runs the moment the
    /// loop is between frames, not at the start of the next one. A frame follows it.</summary>
    public static void PostAwaited(Action action)
    {
        Interlocked.Increment(ref _posted);
        BetweenFrames.Enqueue(action);
        BetweenFramesArrived.Set();
        Request();
    }

    /// <summary>Queues work that must not wait for a frame - another loop's turn, say: it runs on the loop thread the
    /// moment the loop is between frames, and asks for no frame itself. An idle loop runs it and sleeps on.</summary>
    public static void PostBetweenFrames(Action action)
    {
        Interlocked.Increment(ref _requests);
        Interlocked.Increment(ref _posted);
        BetweenFrames.Enqueue(action);
        BetweenFramesArrived.Set();
        Wake();
    }

    /// <summary>Holds the loop thread between frames for <paramref name="milliseconds"/>, running work posted between
    /// frames as it arrives - until the deadline, so work that keeps posting more does not hold the frame back.</summary>
    public static void Pause(double milliseconds, CancellationToken token)
    {
        var deadline = Stopwatch.GetTimestamp() + (long)(milliseconds * Stopwatch.Frequency / 1000);
        try
        {
            for (var left = milliseconds; left >= 1.0; left = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), deadline).TotalMilliseconds)
            {
                if (!BetweenFramesArrived.Wait((int)left, token))
                {
                    return;
                }

                BetweenFramesArrived.Reset();
                while (Stopwatch.GetTimestamp() < deadline && RunOneBetweenFrames())
                {
                }

                if (!BetweenFrames.IsEmpty)
                {
                    BetweenFramesArrived.Set();
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>Something changed - the loop owes another frame. Idempotent and near-free; safe from any thread.</summary>
    public static void Request()
    {
        Interlocked.Increment(ref _frameRequests);
        Interlocked.Increment(ref _requests);
        Wake();
    }

    private static void Wake()
    {
        if (Interlocked.Exchange(ref _wakePending, 1) == 0)
        {
            Pipe.Writer.TryWrite(WakeToken);
        }
    }

    /// <summary>Runs every posted action in order, on the loop thread, at the start of a frame, then the work posted between
    /// frames that waits - what that work posts again is left for the next pause. A wake token read clears the pending wake,
    /// so anything signaled while this frame runs queues a fresh one and becomes the wake for the next frame - never
    /// swallowed.</summary>
    public static void Drain()
    {
        Volatile.Write(ref _loopThread, Environment.CurrentManagedThreadId);
        Interlocked.Exchange(ref _wakePending, 0);
        while (Pipe.Reader.TryRead(out var action))
        {
            if (ReferenceEquals(action, WakeToken))
            {
                Interlocked.Exchange(ref _wakePending, 0);
                continue;
            }

            Interlocked.Decrement(ref _posted);
            try { action(); }
            catch (Exception ex) { Console.WriteLine(ex); }
        }

        RunWaitingBetweenFrames();
    }

    private static bool RunOneBetweenFrames()
    {
        if (!BetweenFrames.TryDequeue(out var action))
        {
            return false;
        }

        Interlocked.Decrement(ref _posted);
        try { action(); }
        catch (Exception ex) { Console.WriteLine(ex); }
        return true;
    }

    /// <summary>Blocks the loop thread until work is in the pipe or a frame is asked for, or <paramref name="timeoutMs"/>
    /// elapses; work posted between frames is run meanwhile, and sleeping goes on after it. The timeout is a safety net,
    /// not a schedule: every source that needs a frame writes here, so it only bounds the damage of one nobody thought of
    /// - a late frame rather than a frozen window.</summary>
    public static void Wait(int timeoutMs, CancellationToken token)
    {
        var deadline = Stopwatch.GetTimestamp() + timeoutMs * Stopwatch.Frequency / 1000;
        var frames = FrameRequests;
        try
        {
            while (true)
            {
                while (Pipe.Reader.TryPeek(out var first) && ReferenceEquals(first, WakeToken))
                {
                    Pipe.Reader.TryRead(out _);
                    Interlocked.Exchange(ref _wakePending, 0);
                }

                if (FrameRequests != frames || Pipe.Reader.TryPeek(out _))
                {
                    return;
                }

                if (RunWaitingBetweenFrames())
                {
                    continue;
                }

                var left = (int)Math.Ceiling(Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), deadline).TotalMilliseconds);
                if (left <= 0)
                {
                    return;
                }

                // What woke the last sleep may have been read since: ask the pipe again.
                if (_sleep is { IsCompleted: true }) _sleep = null;

                if (_sleep == null)
                {
                    var pending = Pipe.Reader.WaitToReadAsync(token);
                    if (pending.IsCompleted)
                    {
                        pending.GetAwaiter().GetResult();   // observe the result; the items stay in the pipe
                        continue;
                    }

                    // Only allocates when the loop actually goes to sleep - i.e. when the UI is idle, which is exactly when nobody cares.
                    _sleep = pending.AsTask();
                }

                if (!_sleep.Wait(left, token))
                {
                    return;
                }

                _sleep = null;
            }
        }
        catch (OperationCanceledException) { _sleep = null; /* shutting down */ }
        catch (AggregateException) { _sleep = null; /* the wait was canceled */ }
    }

    private static bool RunWaitingBetweenFrames()
    {
        var ran = false;
        for (var waiting = BetweenFrames.Count; waiting > 0 && RunOneBetweenFrames(); waiting--)
        {
            ran = true;
        }

        return ran;
    }
}
