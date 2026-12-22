using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The WebGPU device of the page's graphics card and what its render devices share.</summary>
[SupportedOSPlatform("browser")]
internal sealed class WebGpuMainGraphicsDevice : MainGraphicsDevice<WebGpuGraphicsDevice>, IMainGraphicsDevice
{
    public WebGpuMainGraphicsDevice(GpuDevice device, GraphicsSettings settings) : base(settings)
    {
        Device = device;
        Adapter = new WebGpuGraphicsAdapter(device);
        DeviceMemory = new WebGpuDeviceMemory(this);
        Blit = new WebGpuBlit(this);
        ResourceLoaderDevice = new WebGpuGraphicsDevice(this);
        EffectPassShaders = new EffectPassShaderCache(ResourceLoaderDevice);
    }

    public GpuDevice Device { get; }

    public WebGpuGraphicsAdapter Adapter { get; }

    public WebGpuDeviceMemory DeviceMemory { get; }

    public WebGpuBlit Blit { get; }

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

    IGraphicsDevice IMainGraphicsDevice.CreateRenderDevice() => CreateRenderDevice();

    /// <summary>Has the page make the calls written so far; it never waits for the card itself.</summary>
    public void WaitIdle() => Device.Queue.Submit();

    public void ReportLost() => ReportLost(" It was reported lost.");

    /// <summary>Takes the device as lost for <paramref name="reason"/>.</summary>
    public void ReportLost(string reason) => Lose(() => reason);

    /// <summary>A buffer the card copies into for the page to read.</summary>
    public OwnedGpuBuffer CreateReadBackBuffer(ulong size) => new(Device.CreateBuffer(new GpuBufferDescriptor
    {
        Size = size, Usage = GpuBufferUsage.CopyDst | GpuBufferUsage.MapRead
    }));

    protected override WebGpuGraphicsDevice MakeRenderDevice() => new(this);

    protected override void Dispose(bool disposeManaged)
    {
        if (!disposeManaged)
        {
            return;
        }

        ShaderHotReload.Dispose();
        ShaderHotReload.DisposeEffects();
        FlushRetiredAfterIdle();
        DisposeRenderDevices();
        EffectPassShaders.Dispose();
        ResourceLoaderDevice.Dispose();
        FlushRetiredAfterIdle();
        Blit.Dispose();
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
