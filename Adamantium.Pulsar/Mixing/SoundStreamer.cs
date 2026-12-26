using System.Diagnostics;

namespace Adamantium.Pulsar.Mixing;

/// <summary>Reads the streamed sounds that play, on threads of its own, started as sounds are added: a part of one
/// sound at a time on each, so a storage slow to answer holds up only the thread reading it. With no threads, it reads
/// on the one that asks for more, a part of each sound at a time.</summary>
internal sealed class SoundStreamer(int mostThreads) : IDisposable
{
    private readonly Lock _lock = new();
    private readonly AutoResetEvent _wanted = new(false);
    private readonly List<Thread> _threads = [];
    private readonly List<SoundStream> _streams = [];
    // By their channels, at their number's place.
    private readonly Stack<float[]>[] _spare = [.. Enumerable.Range(0, AudioFormat.MostChannels + 1).Select(_ => new Stack<float[]>())];
    // Where the next look for a stream to fill begins: each in turn.
    private int _next;
    // Threads filling or finishing a stream now.
    private int _busy;
    private bool _stopping;
    private string _problem;
    private long _wakes;
    private long _wakesDone;

    /// <summary>Why a sound was last cut off.</summary>
    public string Problem => Volatile.Read(ref _problem);

    /// <summary>All that was wanted is read.</summary>
    public bool IsIdle => Volatile.Read(ref _wakesDone) == Volatile.Read(ref _wakes);

    public void Add(SoundStream stream)
    {
        lock (_lock)
        {
            _streams.Add(stream);
            // As many threads as sounds, up to the most.
            if (_threads.Count < mostThreads && _threads.Count < _streams.Count)
            {
                var thread = new Thread(Run)
                {
                    Name = "Pulsar streams", IsBackground = true, Priority = ThreadPriority.AboveNormal,
                };
                _threads.Add(thread);
                thread.Start();
            }
        }

        Wake();
    }

    /// <summary>Some stream wants more, or is done with. From the output's thread too: it waits for nothing, unless there
    /// are no threads to read on.</summary>
    public void Wake()
    {
        Interlocked.Increment(ref _wakes);
        if (mostThreads > 0)
        {
            _wanted.Set();
            return;
        }

        // A part of each, no more: whoever asks has other work waiting, and asks again as it plays on.
        for (var left = _streams.Count; left > 0 && !Volatile.Read(ref _stopping) && FillNext(); left--)
        {
        }

        Volatile.Write(ref _wakesDone, _wakes);
    }

    public void Dispose()
    {
        Thread[] threads;
        lock (_lock)
        {
            if (_stopping)
            {
                return;
            }

            Volatile.Write(ref _stopping, true);
            threads = [.. _threads];
        }

        _wanted.Set();
        foreach (var thread in threads)
        {
            thread.Join();
        }

        // With no threads, the output's may be reading a part still.
        var wait = new SpinWait();
        while (Volatile.Read(ref _busy) != 0)
        {
            wait.SpinOnce();
        }

        foreach (var stream in _streams)
        {
            Finish(stream);
        }
    }

    private void Run()
    {
        while (!Volatile.Read(ref _stopping))
        {
            if (!FillNext())
            {
                _wanted.WaitOne();
            }
        }

        // The next thread sees it is stopping too.
        _wanted.Set();
    }

    // Fills or finishes the next stream that wants it; false where none does.
    private bool FillNext()
    {
        SoundStream stream;
        bool more;
        long wakes;
        lock (_lock)
        {
            wakes = Volatile.Read(ref _wakes);
            stream = TakeNext(wakes, out more);
            if (stream == null)
            {
                // None filling, and none left to fill: what was wanted by this wake is read.
                if (_busy == 0)
                {
                    Volatile.Write(ref _wakesDone, wakes);
                }

                return false;
            }

            _busy++;
        }

        // Another stream wants filling too: another thread takes it.
        if (more)
        {
            _wanted.Set();
        }

        var released = stream.IsReleased;
        var filled = released ? Release(stream) : Fill(stream);
        lock (_lock)
        {
            stream.IsInHand = false;
            stream.DryAtWake = filled || released ? -1 : wakes;
            if (released)
            {
                _streams.Remove(stream);
                ReturnSamples(stream);
            }

            _busy--;
        }

        return true;
    }

    // Under the lock: the next stream to fill or finish, taken; whether another is there too.
    private SoundStream TakeNext(long wakes, out bool more)
    {
        SoundStream taken = null;
        more = false;
        var count = _streams.Count;
        for (var step = 0; step < count; step++)
        {
            var index = (_next + step) % count;
            var stream = _streams[index];
            if (stream.IsInHand || !(stream.IsReleased || stream.CanFill && stream.DryAtWake != wakes))
            {
                continue;
            }

            if (taken != null)
            {
                more = true;
                break;
            }

            taken = stream;
            stream.IsInHand = true;
            _next = index + 1;
        }

        return taken;
    }

    // Whether frames came.
    private bool Fill(SoundStream stream)
    {
        if (stream.HasAll)
        {
            return false;
        }

        try
        {
            return stream.Fill(stream.Samples ?? TakeSpare(stream.Format.Channels));
        }
        catch (Exception e)
        {
            // Whatever a file or its storage does, the others play on.
            Tell(e);
            Finish(stream);
            return false;
        }
    }

    private bool Release(SoundStream stream)
    {
        Finish(stream);
        return false;
    }

    private void Finish(SoundStream stream)
    {
        try
        {
            stream.Finish();
        }
        catch (Exception e)
        {
            Tell(e);
        }
    }

    private void Tell(Exception e)
    {
        Trace.TraceWarning("A streamed sound was cut off: {0}", e.Message);
        Volatile.Write(ref _problem, e.Message);
    }

    private float[] TakeSpare(int channels)
    {
        lock (_lock)
        {
            if (_spare[channels].TryPop(out var samples))
            {
                return samples;
            }
        }

        return new float[SoundStream.Capacity * channels];
    }

    // Under the lock.
    private void ReturnSamples(SoundStream stream)
    {
        if (stream.Samples != null)
        {
            _spare[stream.Format.Channels].Push(stream.Samples);
        }
    }
}
