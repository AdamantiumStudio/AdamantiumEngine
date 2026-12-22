using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.WebGpu.Effects;
using Adamantium.WebGpu;
using Serilog;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The WebGPU device of the page's graphics card and what its render devices share.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuMainGraphicsDevice : MainGraphicsDevice
{
    private readonly HashSet<string> _reportedUnbound = [];

    public WebGpuMainGraphicsDevice(Gpu gpu, GpuDevice device, GraphicsSettings settings) : base(settings)
    {
        Gpu = gpu;
        Device = device;
        DescriptorModel = DescriptorModel.Sets;
        IsDepthBiasClampEnabled = true;
        GraphicsAdapter = new WebGpuGraphicsAdapter(device);
        DeviceMemory = new WebGpuDeviceMemory(this);
        Samplers = new WebGpuSamplers(device);
        StandIns = new WebGpuStandIns(this);
        Blit = new WebGpuBlit(this);
        DepthClear = new WebGpuDepthClear(this);
        ResourceLoaderDevice = new WebGpuGraphicsDevice(this);
        EffectPassShaders = new EffectPassShaderCache(ResourceLoaderDevice);
    }

    public Gpu Gpu { get; }

    public GpuDevice Device { get; }

    public override WebGpuGraphicsAdapter GraphicsAdapter { get; }

    public WebGpuDeviceMemory DeviceMemory { get; }

    public WebGpuKnownStates KnownStates { get; } = new();

    public ulong Frames { get; private set; }

    public WebGpuSamplers Samplers { get; }

    public WebGpuStandIns StandIns { get; }

    public WebGpuBlit Blit { get; }

    public WebGpuDepthClear DepthClear { get; }

    public override WebGpuGraphicsDevice ResourceLoaderDevice { get; }

    public override IDescriptorManager DescriptorManager { get; } = new WebGpuDescriptorManager();

    public override IEffectPassShaderCache EffectPassShaders { get; }

    public override ulong MemoryBlockBytes => DeviceMemory.Size;

    public override long ImageBytes => CountImageBytes();

    public override long StagingBytes => 0;

    public override WebGpuGraphicsDevice CreateRenderDevice()
    {
        var device = new WebGpuGraphicsDevice(this);
        Register(device);
        device.Disposing += (_, _) => Unregister(device);
        return device;
    }

    /// <summary>The shaders of the first pass of <paramref name="effect"/>; given back to the cache by the caller.
    /// </summary>
    public WebGpuEffectPassShaders ShadersOf(Effect effect)
    {
        var technique = effect.Data.Description.Techniques[0];
        var pass = technique.Passes[0];
        var shaders = (WebGpuEffectPassShaders)EffectPassShaders.Acquire(effect.Data, pass, effect.Name, technique.Name,
            pass.Name);
        if (shaders.UnsupportedReason == null)
        {
            return shaders;
        }

        EffectPassShaders.Release(shaders);
        throw new NotSupportedException(shaders.UnsupportedReason);
    }

    /// <summary>Counts a frame any of its render devices begins, and frees what no frame reads any more.</summary>
    public void BeginFrame()
    {
        Frames++;
        ReleaseRetired();
    }

    /// <summary>Has the page make the calls written so far; it never waits for the card itself.</summary>
    public override void WaitIdle() => Device.Queue.Submit();

    public override void ReportLost() => ReportLost(" It was reported lost.");

    /// <summary>Takes the device as lost for <paramref name="reason"/>.</summary>
    public void ReportLost(string reason) => ReportLost(() => reason);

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
    public GpuBuffer CreateReadBackBuffer(ulong size) => Device.CreateBuffer(new GpuBufferDescriptor
    {
        Size = size, Usage = GpuBufferUsage.CopyDst | GpuBufferUsage.MapRead
    });

    protected override void Dispose(bool disposeManaged)
    {
        if (!disposeManaged)
        {
            return;
        }

        ShaderHotReload.Dispose();
        DisposeRenderDevices();
        DepthClear.Dispose();
        Blit.Dispose();
        EffectPassShaders.Dispose();
        ResourceLoaderDevice.Dispose();
        FlushRetiredAfterIdle();
        StandIns.Dispose();
        Samplers.Dispose();
        DeviceMemory.Dispose();
    }

    private long CountImageBytes()
    {
        List<GraphicsResource> resources = [];
        ResourceLoaderDevice.CollectResources(resources);
        foreach (var device in GraphicsDevices)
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
