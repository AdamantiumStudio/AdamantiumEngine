using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core;

namespace Adamantium.EngineTests;

/// <summary>A graphics service with no device unless a test gives it one: an output added to a platform gets none and
/// draws nothing.</summary>
public class NoDeviceGraphicsService : IGraphicsDeviceService
{
    public bool IsInDebugMode { get; set; }

    public IGraphicsDeviceFactory GraphicsDeviceFactory { get; set; }

    public bool IsReady => false;

    public bool DeviceUpdateNeeded { get; set; }

    public IMainGraphicsDevice MainGraphicsDevice { get; init; }

    public IGraphicsDevice ResourceLoaderDevice => null;

    public IReadOnlyList<IGraphicsDevice> GraphicsDevices => [];

    public void CreateMainDevice(string name)
    {
    }

    public IGraphicsDevice CreateRenderDevice()
    {
        return null;
    }

    public void ChangeOrCreateMainDevice(string name, bool forceUpdate)
    {
    }

    public void RaiseFrameFinished()
    {
    }

    /// <summary>Says the device is about to be made again.</summary>
    public void BeginDeviceChange() => DeviceChangeBegin?.Invoke(this, EventArgs.Empty);

    public event EventHandler<EventArgs> DeviceCreated { add { } remove { } }

    public event EventHandler<EventArgs> DeviceChangeBegin;

    public event EventHandler<EventArgs> DeviceChangeEnd { add { } remove { } }

    public event EventHandler<EventArgs> DeviceLost { add { } remove { } }

    public event EventHandler<EventArgs> DeviceDisposing { add { } remove { } }
}
