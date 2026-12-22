using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>Work that belongs to no frame, such as uploads: committed at once, from any thread.</summary>
internal sealed class MetalAsides(Device device, MetalQueue queue, MetalReleases releases) : IDisposable
{
    private readonly Lock _sync = new();
    private readonly List<MetalCommands> _made = [];
    private readonly List<MetalCommands> _free = [];

    /// <summary>Commits what <paramref name="record"/> records and gives its number on the queue.</summary>
    public ulong Run(Action<MetalCommands> record)
    {
        var commands = Take();
        try
        {
            commands.Begin();
            record(commands);
            return commands.Commit();
        }
        finally
        {
            commands.Abandon();
            lock (_sync)
            {
                _free.Add(commands);
            }
        }
    }

    /// <summary>As <see cref="Run"/>, with <paramref name="memory"/>, disposed once the card has read it.</summary>
    public ulong RunWith(MetalMemory memory, Action<MetalCommands> record)
    {
        using (memory)
        {
            return Run(record);
        }
    }

    /// <summary>Disposes everything; the card is idle by then.</summary>
    public void Dispose()
    {
        foreach (var commands in _made)
        {
            commands.Dispose();
        }

        _made.Clear();
        _free.Clear();
    }

    private MetalCommands Take()
    {
        releases.ReleaseDone();
        lock (_sync)
        {
            for (var i = 0; i < _free.Count; i++)
            {
                if (_free[i].IsDone)
                {
                    var free = _free[i];
                    _free.RemoveAt(i);
                    return free;
                }
            }

            var made = new MetalCommands(device, queue);
            _made.Add(made);
            return made;
        }
    }
}
