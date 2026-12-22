using System;
using System.Collections.Generic;
using Serilog;

namespace Adamantium.Graphics.Core;

/// <summary>GPU resources let go of, held until no frame of the main device's render devices can read them.</summary>
/// <param name="main">The device whose render devices may read them.</param>
/// <param name="devicesLock">What guards its list: none is disposed while it is asked about its frames.</param>
public sealed class RetiredResources(IMainGraphicsDevice main, object devicesLock)
{
    private readonly List<(IDisposable Resource, IGraphicsDevice[] Devices, ulong[] Due)> _retired = [];
    private readonly List<IGraphicsDevice> _devices = [];
    private readonly HashSet<IGraphicsDevice> _idle = [];

    /// <summary>Takes a resource over for disposal once no submitted work can still reference it.</summary>
    public void Add(IDisposable resource)
    {
        if (resource == null)
        {
            return;
        }

        (resource as GraphicsResource)?.MarkRetired();
        lock (devicesLock)
        {
            CollectDevices();
            var devices = _devices.ToArray();
            var due = new ulong[devices.Length];
            for (var i = 0; i < devices.Length; i++)
            {
                // Each begin waits for the frame MaxFramesInFlight back.
                due[i] = devices[i].FrameTicket + devices[i].MaxFramesInFlight + 1;
            }

            _retired.Add((resource, devices, due));
        }
    }

    /// <summary>Disposes what no frame can read any more.</summary>
    public void Release()
    {
        List<IDisposable> due = null;
        lock (devicesLock)
        {
            if (_retired.Count == 0)
            {
                return;
            }

            CollectDevices();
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

    /// <summary>Disposes all of them without waiting for frames; the caller has waited for the device.</summary>
    public void ReleaseAll()
    {
        List<IDisposable> all = [];
        lock (devicesLock)
        {
            foreach (var (resource, _, _) in _retired)
            {
                all.Add(resource);
            }

            _retired.Clear();
        }

        foreach (var resource in all)
        {
            resource.Dispose();
        }
    }

    private void CollectDevices()
    {
        _devices.Clear();
        main.CollectDevices(_devices);
    }

    private bool IsDue(IGraphicsDevice[] devices, ulong[] due)
    {
        for (var i = 0; i < devices.Length; i++)
        {
            // A device that is gone, or one with no frame in flight, executes nothing, so its vote is dropped.
            if (_devices.Contains(devices[i]) && !_idle.Contains(devices[i]) && devices[i].FrameTicket < due[i])
            {
                return false;
            }
        }

        return true;
    }
}
