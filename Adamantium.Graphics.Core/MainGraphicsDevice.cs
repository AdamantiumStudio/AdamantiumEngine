using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Serilog;

namespace Adamantium.Graphics.Core;

/// <summary>The device of one graphics card, whatever draws on it: keeps the render devices made on it and what was let
/// go of. A back end adds the card itself.</summary>
public abstract partial class MainGraphicsDevice(GraphicsSettings settings) : DisposableBase, IMainGraphicsDevice
{
    private readonly Lock _devicesLock = new();
    private readonly List<IGraphicsDevice> _devices = [];
    private int _lost;
    private int _allocationsToAllow;
    private int _allocationsToRefuse;

    public event Action Lost;

    public event Action FrameFinished;

    public GraphicsSettings Settings { get; } = settings;

    public ShaderHotReload ShaderHotReload { get; } = new();

    public bool IsLost => Volatile.Read(ref _lost) != 0;

    public IReadOnlyList<IGraphicsDevice> GraphicsDevices
    {
        get
        {
            lock (_devicesLock)
            {
                return _devices.ToArray();
            }
        }
    }

    public abstract GraphicsAdapter GraphicsAdapter { get; }

    public abstract IGraphicsDevice ResourceLoaderDevice { get; }

    public abstract IDescriptorManager DescriptorManager { get; }

    public abstract IEffectPassShaderCache EffectPassShaders { get; }

    public abstract ulong MemoryBlockBytes { get; }

    public abstract long ImageBytes { get; }

    public abstract long StagingBytes { get; }

    public DescriptorModel DescriptorModel { get; protected set; }

    public bool IsTessellationEnabled { get; protected set; }

    public bool IsDepthClampEnabled { get; protected set; }

    public bool IsDepthBiasClampEnabled { get; protected set; }

    public bool IsFillModeNonSolidEnabled { get; protected set; }

    public bool IsMultiDrawIndirectEnabled { get; protected set; }

    public uint MaxDrawIndirectCount { get; protected set; } = 1;

    public bool IsMeshShaderEnabled { get; protected set; }

    public bool IsTaskShaderEnabled { get; protected set; }

    public bool IsRayTracingEnabled { get; protected set; }

    /// <summary>Makes a render device and puts it on the list with <see cref="Register"/>.</summary>
    public abstract IGraphicsDevice CreateRenderDevice();

    public abstract void WaitIdle();

    public abstract void ReportLost();

    public void CollectDevices(List<IGraphicsDevice> into)
    {
        lock (_devicesLock)
        {
            into.AddRange(_devices);
        }
    }

    /// <summary>The render device <paramref name="deviceId"/> names, or null.</summary>
    public IGraphicsDevice GetDeviceById(Guid deviceId)
    {
        lock (_devicesLock)
        {
            return _devices.Find(device => device.DeviceId == deviceId);
        }
    }

    public void RemoveDevice(IGraphicsDevice device)
    {
        // Only a render device of this one: not the resource loader, nor one of another card or already let go of.
        if (Unregister(device))
        {
            device.Dispose();
        }
    }

    /// <summary>Takes the render device <paramref name="deviceId"/> names off this one and disposes it.</summary>
    public void RemoveDeviceById(Guid deviceId) => RemoveDevice(GetDeviceById(deviceId));

    public IGraphicsDevice UpdateDevice(Guid deviceId)
    {
        var device = GetDeviceById(deviceId);
        if (!Unregister(device))
        {
            return null;
        }

        device.Dispose();
        return CreateRenderDevice();
    }

    public void OnFrameFinished() => FrameFinished?.Invoke();

    /// <summary>For tests: after <paramref name="after"/> allocations of GPU memory are given, the next
    /// <paramref name="allocations"/> are refused as a full card refuses them; 0 gives memory again.</summary>
    public void RefuseMemory(int allocations, int after = 0)
    {
        Volatile.Write(ref _allocationsToAllow, Math.Max(0, after));
        Volatile.Write(ref _allocationsToRefuse, Math.Max(0, allocations));
    }

    /// <summary>Whether this allocation is one <see cref="RefuseMemory"/> said to refuse; counted as refused. Asked by
    /// whatever hands out GPU memory, before it does.</summary>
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

    /// <summary>Puts a render device just made on the list, until it is disposed or removed.</summary>
    protected void Register(IGraphicsDevice device)
    {
        lock (_devicesLock)
        {
            _devices.Add(device);
        }
    }

    /// <summary>Takes a render device off the list; false when it is not there. Called before any of it is freed: a
    /// device on the list may be asked about its frames.</summary>
    protected bool Unregister(IGraphicsDevice device)
    {
        lock (_devicesLock)
        {
            return _devices.Remove(device);
        }
    }

    /// <summary>Takes the device as lost, the first time only: logs what <paramref name="describe"/> says of it and
    /// raises <see cref="Lost"/>.</summary>
    protected void ReportLost(Func<string> describe)
    {
        if (Interlocked.Exchange(ref _lost, 1) != 0)
        {
            return;
        }

        Log.Logger.Error($"The GPU lost the device; a new one has to be made.{describe()}");
        Lost?.Invoke();
    }

    /// <summary>Disposes the effects reloaded, the render devices and all that was retired; the card is idle by then.
    /// </summary>
    protected void DisposeRenderDevices()
    {
        ShaderHotReload.DisposeEffects();
        FlushRetiredAfterIdle();
        foreach (var device in GraphicsDevices)
        {
            device.Dispose();
        }

        // What the devices retired as they went.
        FlushRetiredAfterIdle();
    }
}
