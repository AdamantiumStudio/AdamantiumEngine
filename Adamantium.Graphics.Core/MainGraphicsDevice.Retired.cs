using System;
using System.Collections.Generic;
using Serilog;

namespace Adamantium.Graphics.Core;

public abstract partial class MainGraphicsDevice
{
    private readonly List<(IDisposable Resource, IGraphicsDevice[] Devices, ulong[] Due)> _retired = [];
    private readonly HashSet<IGraphicsDevice> _idle = [];

    public void RetireResource(IDisposable resource)
    {
        if (resource == null)
        {
            return;
        }

        (resource as GraphicsResource)?.MarkRetired();
        lock (_devicesLock)
        {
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

    /// <summary>Disposes what was retired and no frame can read any more. Called as frames begin, and between them by
    /// whoever draws while nothing does. A back end whose card gives memory back later overrides it.</summary>
    public virtual void ReleaseRetired()
    {
        List<IDisposable> due = null;

        // The list's own lock: a device disposed while it is asked about its frames would have no fences to look at.
        lock (_devicesLock)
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

    /// <summary>Disposes all that was retired without waiting for frames; the caller has waited for the device.
    /// </summary>
    public void FlushRetiredAfterIdle()
    {
        List<IDisposable> all = [];
        lock (_devicesLock)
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
