using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>Memory let go of, disposed once the card has done the work committed by then: Metal holds none itself.</summary>
internal sealed class MetalReleases(MetalQueue queue, MetalResidency residency) : IDisposable
{
    private readonly Lock _sync = new();
    private readonly List<(IDisposable Resource, Allocation Listed, ulong Number)> _waiting = [];

    /// <summary>Takes over what is not listed as the card's memory itself, such as a view of an image.</summary>
    public void Add(IDisposable resource) => Add(resource, null);

    /// <summary>Takes over memory the residency lists, which stays listed until it goes.</summary>
    public void AddListed(Allocation memory) => Add(memory, memory);

    /// <summary>Waits for the work committed by now, then disposes <paramref name="memory"/> and takes it off the list:
    /// nothing uses it on return.</summary>
    public void ReleaseNow(Allocation memory)
    {
        queue.Wait(queue.Last);
        Release(memory, memory);
        residency.Commit();
    }

    /// <summary>Disposes what the card has done with.</summary>
    public void ReleaseDone()
    {
        lock (_sync)
        {
            for (var i = _waiting.Count - 1; i >= 0; i--)
            {
                if (queue.IsDone(_waiting[i].Number))
                {
                    Release(_waiting[i].Resource, _waiting[i].Listed);
                    _waiting.RemoveAt(i);
                }
            }
        }

        // The list holds what is taken off it until told, and no work may come to tell it.
        residency.Commit();
    }

    /// <summary>Disposes everything; the card is idle by then.</summary>
    public void Dispose()
    {
        lock (_sync)
        {
            foreach (var (resource, listed, _) in _waiting)
            {
                Release(resource, listed);
            }

            _waiting.Clear();
        }
    }

    private void Add(IDisposable resource, Allocation listed)
    {
        var number = queue.Last;
        if (queue.IsDone(number))
        {
            Release(resource, listed);
            return;
        }

        lock (_sync)
        {
            _waiting.Add((resource, listed, number));
        }
    }

    private void Release(IDisposable resource, Allocation listed)
    {
        if (listed != null)
        {
            residency.Remove(listed);
        }

        resource.Dispose();
    }
}
