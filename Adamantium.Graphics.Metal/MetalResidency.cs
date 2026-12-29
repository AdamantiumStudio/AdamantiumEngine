using System;
using System.Threading;
using Adamantium.Metal;
using QuantumBinding.Utils;

namespace Adamantium.Graphics.Metal;

/// <summary>The memory shaders may read: Metal 4 keeps on the card only what is listed here.</summary>
internal sealed class MetalResidency : IDisposable
{
    private const ulong ExpectedCount = 1024;

    private readonly Lock _sync = new();
    private bool _isChanged;

    public MetalResidency(Device device)
    {
        using var descriptor = new ResidencySetDescriptor { InitialCapacity = ExpectedCount };
        Set = device.NewResidencySet(descriptor);
    }

    public ResidencySet Set { get; }

    /// <summary>Lists <paramref name="memory"/> for the work committed from now on.</summary>
    public void Add(Allocation memory)
    {
        lock (_sync)
        {
            Set.AddAllocation(memory);
            _isChanged = true;
        }
    }

    /// <summary>Takes <paramref name="memory"/> off the list, no work reading it any more.</summary>
    public void Remove(Allocation memory)
    {
        lock (_sync)
        {
            Set.RemoveAllocation(memory);
            _isChanged = true;
        }
    }

    /// <summary>Tells the card of what was added and removed since the last time.</summary>
    public void Commit()
    {
        lock (_sync)
        {
            if (!_isChanged)
            {
                return;
            }

            // Memory taken off the list is freed here, and leaves its device to a pool, which threads of .NET have none of.
            using var pool = AutoreleasePool.Create();
            Set.Commit();
            _isChanged = false;
        }
    }

    /// <summary>Keeps other threads from changing the list until disposed: Metal reads it as it takes work.</summary>
    public Lock.Scope Hold() => _sync.EnterScope();

    public void Dispose() => Set.Dispose();
}
