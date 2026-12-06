using System;
using System.Buffers;
using System.Runtime.CompilerServices;

namespace Adamantium.UI.Core.Data;

/// <summary>One source's single subscription in <see cref="SharedSourceRegistry"/>, fanned out to the bindings that watch
/// it.</summary>
internal abstract class SharedSourceEntry
{
    private static readonly object Present = new();
    // Weak SET of subscribers: O(1) add/remove, and a subscriber whose target was GC'd is dropped automatically.
    private readonly ConditionalWeakTable<BindingExpression, object> _subscribers = new();
    private readonly object _gate = new();
    private int _count;

    public void Add(BindingExpression b)
    {
        lock (_gate)
        {
            if (_subscribers.TryAdd(b, Present))
            {
                _count++;
            }
        }
    }

    public bool Remove(BindingExpression b)
    {
        lock (_gate)
        {
            if (_subscribers.Remove(b))
            {
                _count--;
            }

            return _count == 0;
        }
    }

    public abstract void Detach();

    // Snapshot subscribers under the gate, then call out outside it, since a producer binding may re-enter
    // Subscribe/Unsubscribe. A snapshot of its OWN per fire: a subscriber can make the source fire again before this
    // one is through, and a shared one would be emptied under it.
    protected void Fire<TArgs>(object sender, TArgs e, Action<BindingExpression, object, TArgs> call)
    {
        var pool = ArrayPool<BindingExpression>.Shared;
        BindingExpression[] fire;
        var n = 0;

        lock (_gate)
        {
            fire = pool.Rent(Math.Max(_count, 1));
            foreach (var kv in _subscribers)
            {
                if (n == fire.Length)
                {
                    var grown = pool.Rent(n * 2);
                    Array.Copy(fire, grown, n);
                    Array.Clear(fire, 0, n);
                    pool.Return(fire);
                    fire = grown;
                }

                fire[n++] = kv.Key;
            }
        }

        try
        {
            for (var i = 0; i < n; i++)
            {
                call(fire[i], sender, e);
            }
        }
        finally
        {
            Array.Clear(fire, 0, n);
            pool.Return(fire);
        }
    }
}
