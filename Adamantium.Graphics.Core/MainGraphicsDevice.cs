using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Core;
using Serilog;

namespace Adamantium.Graphics.Core;

/// <summary>A main device of any back end: its render devices, retired resources and loss.</summary>
public abstract class MainGraphicsDevice<TDevice> : DisposableBase where TDevice : DisposableObject, IGraphicsDevice
{
    private readonly List<TDevice> _devices = [];
    private readonly List<(IDisposable Resource, IGraphicsDevice[] Devices, ulong[] Due)> _retired = [];
    private readonly HashSet<IGraphicsDevice> _idle = [];
    private readonly object _sync = new();
    private int _lost;
    private int _allocationsToAllow;
    private int _allocationsToRefuse;

    protected MainGraphicsDevice(GraphicsSettings settings)
    {
        Settings = settings;
    }

    public event Action Lost;

    public event Action FrameFinished;

    public GraphicsSettings Settings { get; }

    public bool IsLost => Volatile.Read(ref _lost) != 0;

    public IReadOnlyList<IGraphicsDevice> GraphicsDevices
    {
        get
        {
            lock (_sync)
            {
                return _devices.ToArray();
            }
        }
    }

    /// <summary>Adds the render devices, as they are at this moment, to <paramref name="into"/>.</summary>
    public void CollectDevices(List<IGraphicsDevice> into)
    {
        lock (_sync)
        {
            into.AddRange(_devices);
        }
    }

    /// <summary>Makes a render device on this graphics card, for one window or offscreen view.</summary>
    public TDevice CreateRenderDevice()
    {
        var device = MakeRenderDevice();
        lock (_sync)
        {
            _devices.Add(device);
        }

        device.Disposing += (_, _) => Unregister(device);
        return device;
    }

    /// <summary>Disposes <paramref name="device"/> when it is a render device of this card.</summary>
    public void RemoveDevice(IGraphicsDevice device)
    {
        if (FindDevice(device) is { } own && Unregister(own))
        {
            own.Dispose();
        }
    }

    /// <summary>The render device <paramref name="deviceId"/> names, or null.</summary>
    public TDevice GetDeviceById(Guid deviceId)
    {
        lock (_sync)
        {
            return _devices.Find(own => own.DeviceId == deviceId);
        }
    }

    /// <summary>Disposes the render device <paramref name="deviceId"/> names and makes a new one instead.</summary>
    public IGraphicsDevice UpdateDevice(Guid deviceId)
    {
        if (GetDeviceById(deviceId) is not { } device || !Unregister(device))
        {
            return null;
        }

        device.Dispose();
        return CreateRenderDevice();
    }

    /// <summary>Hands a GPU resource over for disposal once no submitted work can still reference it.</summary>
    public void RetireResource(IDisposable resource)
    {
        if (resource == null)
        {
            return;
        }

        (resource as GraphicsResource)?.MarkRetired();
        lock (_sync)
        {
            // Any render device of the card may read the resource, so each has to be done with its frames.
            var devices = new IGraphicsDevice[_devices.Count];
            var due = new ulong[devices.Length];
            for (var i = 0; i < devices.Length; i++)
            {
                devices[i] = _devices[i];

                // Each begin waits for the frame MaxFramesInFlight back.
                due[i] = devices[i].FrameTicket + devices[i].MaxFramesInFlight + 1;
            }

            _retired.Add((resource, devices, due));
        }
    }

    /// <summary>Called by a render device as it begins a frame, its wait for an earlier one over.</summary>
    public void OnFrameStarted() => ReleaseRetired();

    /// <summary>Disposes what was retired and no frame can read any more.</summary>
    public void ReleaseRetired()
    {
        List<IDisposable> due = null;
        lock (_sync)
        {
            if (_retired.Count == 0)
            {
                return;
            }

            _idle.Clear();
            foreach (var device in _devices)
            {
                if (device.HasNoFramesInFlight)
                {
                    _idle.Add(device);
                }
            }

            for (var i = _retired.Count - 1; i >= 0; i--)
            {
                if (!IsDue(_retired[i].Devices, _retired[i].Due))
                {
                    continue;
                }

                (due ??= []).Add(_retired[i].Resource);
                _retired.RemoveAt(i);
            }
        }

        if (due == null)
        {
            return;
        }

        // One that fails to go must not hold up the rest: they are off the list already.
        foreach (var resource in due)
        {
            try
            {
                resource.Dispose();
            }
            catch (Exception e)
            {
                Log.Logger.Error(e, "A retired {Resource} failed to dispose", resource.GetType().Name);
            }
        }
    }

    /// <summary>Disposes all that was retired without waiting for frames; the device is idle by then.</summary>
    public void FlushRetiredAfterIdle()
    {
        List<IDisposable> due = [];
        lock (_sync)
        {
            foreach (var (resource, _, _) in _retired)
            {
                due.Add(resource);
            }

            _retired.Clear();
        }

        foreach (var resource in due)
        {
            resource.Dispose();
        }
    }

    public void OnFrameFinished() => FrameFinished?.Invoke();

    /// <summary>For tests: after <paramref name="after"/> allocations, the next ones are refused; 0 ends it.</summary>
    public void RefuseMemory(int allocations, int after = 0)
    {
        Volatile.Write(ref _allocationsToAllow, Math.Max(0, after));
        Volatile.Write(ref _allocationsToRefuse, Math.Max(0, allocations));
    }

    /// <summary>Whether this allocation is one <see cref="RefuseMemory"/> refuses; counted as one.</summary>
    public bool TakeRefusal()
    {
        if (Volatile.Read(ref _allocationsToRefuse) == 0)
        {
            return false;
        }

        if (Interlocked.Decrement(ref _allocationsToAllow) >= 0)
        {
            return false;
        }

        Volatile.Write(ref _allocationsToAllow, 0);
        var left = Volatile.Read(ref _allocationsToRefuse);
        while (left > 0)
        {
            var seen = Interlocked.CompareExchange(ref _allocationsToRefuse, left - 1, left);
            if (seen == left)
            {
                return true;
            }

            left = seen;
        }

        return false;
    }

    protected abstract TDevice MakeRenderDevice();

    /// <summary>The render device of this card <paramref name="device"/> is, or null.</summary>
    protected TDevice FindDevice(IGraphicsDevice device)
    {
        lock (_sync)
        {
            return _devices.Find(own => ReferenceEquals(own, device));
        }
    }

    /// <summary>Takes the device as lost, once; what <paramref name="describe"/> gives is logged.</summary>
    protected void Lose(Func<string> describe)
    {
        if (Interlocked.Exchange(ref _lost, 1) != 0)
        {
            return;
        }

        Log.Logger.Error($"The GPU lost the device; a new one has to be made.{describe()}");
        Lost?.Invoke();
    }

    /// <summary>Disposes every render device, then what they retired as they went.</summary>
    protected void DisposeRenderDevices()
    {
        foreach (var device in GraphicsDevices)
        {
            device.Dispose();
        }

        FlushRetiredAfterIdle();
    }

    private bool Unregister(TDevice device)
    {
        lock (_sync)
        {
            return _devices.Remove(device);
        }
    }

    private bool IsDue(IGraphicsDevice[] devices, ulong[] due)
    {
        for (var i = 0; i < devices.Length; i++)
        {
            // A device that is gone, or one with no frame in flight, executes nothing, so its vote is dropped.
            var isListed = _devices.Exists(own => ReferenceEquals(own, devices[i]));
            if (isListed && !_idle.Contains(devices[i]) && devices[i].FrameTicket < due[i])
            {
                return false;
            }
        }

        return true;
    }
}
