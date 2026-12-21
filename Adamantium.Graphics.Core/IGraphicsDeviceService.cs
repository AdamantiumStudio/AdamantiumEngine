using System;
using System.Collections.Generic;
using Adamantium.Graphics.Core.Presentation;

namespace Adamantium.Graphics.Core;

/// <summary>
/// Interface of GraphicsDeviceService
/// </summary>
public interface IGraphicsDeviceService
{
    bool IsInDebugMode { get; set; }
       
    IGraphicsDeviceFactory GraphicsDeviceFactory { get; }
       
    /// <summary>
    /// Creates the main device of the graphics card the back end picks, named <paramref name="name"/>
    /// </summary>
    void CreateMainDevice(string name);

    IGraphicsDevice CreateRenderDevice();

    void ChangeOrCreateMainDevice(string name, bool forceUpdate);

    void RaiseFrameFinished();
      
    bool IsReady { get; }
      
    bool DeviceUpdateNeeded { get; set; }
      
    /// <summary>
    /// Event raising after <see cref="MainGraphicsDevice"/> was created
    /// </summary>
    event EventHandler<EventArgs> DeviceCreated;

    /// <summary>
    /// Event raising before <see cref="MainGraphicsDevice"/> is going to be recreated
    /// </summary>
    event EventHandler<EventArgs> DeviceChangeBegin;

    /// <summary>
    /// Event raising after <see cref="MainGraphicsDevice"/> was created again
    /// </summary>
    event EventHandler<EventArgs> DeviceChangeEnd;

    /// <summary>
    /// Event raising when something in <see cref="MainGraphicsDevice"/> went wrong and device could not work properly anymore
    /// </summary>
    event EventHandler<EventArgs> DeviceLost;

    /// <summary>
    /// Event raising when <see cref="MainGraphicsDevice"/> is disposing
    /// </summary>
    event EventHandler<EventArgs> DeviceDisposing;

    IMainGraphicsDevice MainGraphicsDevice { get;}
      
    IGraphicsDevice ResourceLoaderDevice { get; }
      
    IReadOnlyList<IGraphicsDevice> GraphicsDevices { get; }

}