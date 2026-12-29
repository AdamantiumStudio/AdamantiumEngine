using System;
using System.Threading;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>The one queue of a graphics card: it numbers what is committed, and tells what the card has done.</summary>
internal sealed class MetalQueue : IDisposable
{
    private const ulong Second = 1000;

    private readonly Lock _sync = new();
    private readonly CommandQueue _queue;
    private readonly SharedEvent _done;
    private readonly MetalResidency _residency;
    private readonly CommandBuffer[] _committed = new CommandBuffer[1];
    private ulong _last;
    private bool _hasFailed;

    public MetalQueue(Device device, MetalResidency residency)
    {
        _queue = device.NewCommandQueue();
        _done = device.NewSharedEvent();
        _residency = residency;
        _queue.AddResidencySet(residency.Set);
    }

    /// <summary>Raised, on a thread of Metal's, when the card could not do what was committed; told why.</summary>
    public event Action<string> Failed;

    /// <summary>The number of the last work committed.</summary>
    public ulong Last => Volatile.Read(ref _last);

    public bool IsIdle => IsDone(Last);

    /// <summary>Commits <paramref name="commands"/> after all committed before, and gives their number.</summary>
    public ulong Commit(CommandBuffer commands, CommitOptions options)
    {
        // What Metal makes on the way it leaves to a pool, which threads of .NET have none of.
        using var pool = AutoreleasePool.Create();
        lock (_sync)
        {
            using var held = _residency.Hold();
            _residency.Commit();
            _committed[0] = commands;
            _queue.Commit(_committed, 1, options);
            return GiveNumber();
        }
    }

    /// <summary>Has <paramref name="timeline"/> reach <paramref name="value"/> once what is committed is done. It has a
    /// number itself, given back: who waits for that one finds the value reached.</summary>
    public ulong Signal(SharedEvent timeline, ulong value)
    {
        lock (_sync)
        {
            _queue.SignalEvent(timeline, value);
            return GiveNumber();
        }
    }

    /// <summary>Shows <paramref name="drawable"/> once what is committed is done; it was waited for before that.</summary>
    public void Show(Drawable drawable)
    {
        using var pool = AutoreleasePool.Create();
        lock (_sync)
        {
            _queue.SignalDrawable(drawable);
        }

        drawable.Present();
    }

    /// <summary>Has what is committed later wait until <paramref name="drawable"/> may be drawn into.</summary>
    public void WaitFor(Drawable drawable)
    {
        lock (_sync)
        {
            _queue.WaitForDrawable(drawable);
        }
    }

    /// <summary>Keeps <paramref name="memory"/>, listed by its owner, on the card for the work committed from now on.</summary>
    public void AddMemory(ResidencySet memory)
    {
        lock (_sync)
        {
            _queue.AddResidencySet(memory);
        }
    }

    public void RemoveMemory(ResidencySet memory)
    {
        lock (_sync)
        {
            _queue.RemoveResidencySet(memory);
        }
    }

    public bool IsDone(ulong number) => _done.SignaledValue >= number;

    /// <summary>Waits for the work of <paramref name="number"/>; false when it takes longer.</summary>
    public bool Wait(ulong number, ulong milliseconds) =>
        IsDone(number) || _done.WaitUntilSignaledValue(number, milliseconds);

    /// <summary>Waits for the work of <paramref name="number"/>, however long, unless the card fails.</summary>
    public void Wait(ulong number)
    {
        while (!Wait(number, Second) && !Volatile.Read(ref _hasFailed))
        {
        }
    }

    public void ReportFailure(string reason)
    {
        Volatile.Write(ref _hasFailed, true);
        Failed?.Invoke(reason);
    }

    public void Dispose()
    {
        _queue.RemoveResidencySet(_residency.Set);
        _done.Dispose();
        _queue.Dispose();
    }

    /// <summary>Gives what was queued last the next number, which the card reports once it is done.</summary>
    private ulong GiveNumber()
    {
        _queue.SignalEvent(_done, _last + 1);
        Volatile.Write(ref _last, _last + 1);
        return _last;
    }
}
