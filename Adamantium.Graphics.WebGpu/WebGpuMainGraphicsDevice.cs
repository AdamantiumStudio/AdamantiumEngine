using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.WebGpu;
using Serilog;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The WebGPU device of the page's graphics card and what its render devices share.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuMainGraphicsDevice : DisposableBase, IMainGraphicsDevice
{
    private readonly List<WebGpuGraphicsDevice> _devices = [];
    private readonly RetiredResources _retired;
    private readonly HashSet<string> _reportedUnbound = [];
    private int _allocationsToAllow;
    private int _allocationsToRefuse;

    public WebGpuMainGraphicsDevice(Gpu gpu, GpuDevice device, GraphicsSettings settings)
    {
        _retired = new RetiredResources(this, _devices);
        Settings = settings;
        Gpu = gpu;
        Device = device;
        Adapter = new WebGpuGraphicsAdapter(device);
        DeviceMemory = new WebGpuDeviceMemory(this);
        Samplers = new WebGpuSamplers(device);
        StandIns = new WebGpuStandIns(this);
        Blit = new WebGpuBlit(this);
        DepthClear = new WebGpuDepthClear(device);
        ResourceLoaderDevice = new WebGpuGraphicsDevice(this);
        EffectPassShaders = new EffectPassShaderCache(ResourceLoaderDevice);
    }

    public event Action Lost;

    public event Action FrameFinished;

    public GraphicsSettings Settings { get; }

    public bool IsLost { get; private set; }

    public IReadOnlyList<IGraphicsDevice> GraphicsDevices => _devices.ToArray();

    public Gpu Gpu { get; }

    public GpuDevice Device { get; }

    public WebGpuGraphicsAdapter Adapter { get; }

    public WebGpuDeviceMemory DeviceMemory { get; }

    public WebGpuKnownStates KnownStates { get; } = new();

    public ulong Frames { get; private set; }

    public WebGpuSamplers Samplers { get; }

    public WebGpuStandIns StandIns { get; }

    public WebGpuBlit Blit { get; }

    public WebGpuDepthClear DepthClear { get; }

    public WebGpuGraphicsDevice ResourceLoaderDevice { get; }

    public ShaderHotReload ShaderHotReload { get; } = new();

    public IDescriptorManager DescriptorManager { get; } = new WebGpuDescriptorManager();

    public IEffectPassShaderCache EffectPassShaders { get; }

    public DescriptorModel DescriptorModel => DescriptorModel.Sets;

    GraphicsAdapter IMainGraphicsDevice.GraphicsAdapter => Adapter;

    IGraphicsDevice IMainGraphicsDevice.ResourceLoaderDevice => ResourceLoaderDevice;

    public ulong MemoryBlockBytes => DeviceMemory.Size;

    public long ImageBytes => CountImageBytes();

    public long StagingBytes => 0;

    public bool IsTessellationEnabled => false;

    public bool IsDepthClampEnabled => false;

    public bool IsDepthBiasClampEnabled => true;

    public bool IsFillModeNonSolidEnabled => false;

    public bool IsMultiDrawIndirectEnabled => false;

    public uint MaxDrawIndirectCount => 1;

    public bool IsMeshShaderEnabled => false;

    public bool IsTaskShaderEnabled => false;

    public void CollectDevices(List<IGraphicsDevice> into) => into.AddRange(_devices);

    public IGraphicsDevice CreateRenderDevice()
    {
        var device = new WebGpuGraphicsDevice(this);
        _devices.Add(device);
        return device;
    }

    public void RemoveDevice(IGraphicsDevice device) => FindDevice(device)?.Dispose();

    public IGraphicsDevice UpdateDevice(Guid deviceId)
    {
        if (_devices.Find(own => own.DeviceId == deviceId) is not { } device)
        {
            return null;
        }

        device.Dispose();
        return CreateRenderDevice();
    }

    /// <summary>Takes a render device, which is being disposed, off the list.</summary>
    public void LetGoOf(WebGpuGraphicsDevice device) => _devices.Remove(device);

    public void RetireResource(IDisposable resource) => _retired.Add(resource);

    public void ReleaseRetired() => _retired.Release();

    public void FlushRetiredAfterIdle() => _retired.ReleaseAll();

    public void OnFrameFinished() => FrameFinished?.Invoke();

    /// <summary>For tests: after <paramref name="after"/> allocations, the next ones are refused; 0 ends it.</summary>
    public void RefuseMemory(int allocations, int after = 0)
    {
        _allocationsToAllow = Math.Max(0, after);
        _allocationsToRefuse = Math.Max(0, allocations);
    }

    /// <summary>Whether this allocation is one <see cref="RefuseMemory"/> refuses; counted as one.</summary>
    public bool TakeRefusal()
    {
        if (_allocationsToRefuse == 0)
        {
            return false;
        }

        if (_allocationsToAllow > 0)
        {
            _allocationsToAllow--;
            return false;
        }

        _allocationsToRefuse--;
        return true;
    }

    /// <summary>Counts a frame any of its render devices begins, and frees what no frame reads any more.</summary>
    public void BeginFrame()
    {
        Frames++;
        ReleaseRetired();
    }

    /// <summary>Has the page make the calls written so far; it never waits for the card itself.</summary>
    public void WaitIdle() => Device.Queue.Submit();

    public void ReportLost() => ReportLost(" It was reported lost.");

    /// <summary>Takes the device as lost for <paramref name="reason"/>.</summary>
    public void ReportLost(string reason)
    {
        if (IsLost)
        {
            return;
        }

        IsLost = true;
        Log.Logger.Error($"The GPU lost the device; a new one has to be made.{reason}");
        Lost?.Invoke();
    }

    /// <summary>Logs, once for every effect of the name, that a parameter is not bound.</summary>
    public void ReportUnbound(string effect, string parameter)
    {
        var key = $"{effect}.{parameter}";
        if (_reportedUnbound.Add(key))
        {
            Log.Logger.Warning("{Key} is not bound to a live resource: the pass reads a stand-in.", key);
        }
    }

    /// <summary>A buffer the card copies into for the page to read.</summary>
    public OwnedGpuBuffer CreateReadBackBuffer(ulong size) => new(Device.CreateBuffer(new GpuBufferDescriptor
    {
        Size = size, Usage = GpuBufferUsage.CopyDst | GpuBufferUsage.MapRead
    }));

    protected override void Dispose(bool disposeManaged)
    {
        if (!disposeManaged)
        {
            return;
        }

        ShaderHotReload.Dispose();
        ShaderHotReload.DisposeEffects();
        FlushRetiredAfterIdle();
        foreach (var device in _devices.ToArray())
        {
            device.Dispose();
        }

        FlushRetiredAfterIdle();
        EffectPassShaders.Dispose();
        ResourceLoaderDevice.Dispose();
        FlushRetiredAfterIdle();
        DepthClear.Dispose();
        Blit.Dispose();
        StandIns.Dispose();
        Samplers.Dispose();
        DeviceMemory.Dispose();
    }

    private WebGpuGraphicsDevice FindDevice(IGraphicsDevice device) =>
        _devices.Find(own => ReferenceEquals(own, device));

    private long CountImageBytes()
    {
        List<GraphicsResource> resources = [];
        ResourceLoaderDevice.CollectResources(resources);
        foreach (var device in _devices)
        {
            device.CollectResources(resources);
        }

        var bytes = 0L;
        foreach (var resource in resources)
        {
            if (resource is ITexture)
            {
                bytes += (long)resource.DeviceMemoryBytes;
            }
        }

        return bytes;
    }
}
