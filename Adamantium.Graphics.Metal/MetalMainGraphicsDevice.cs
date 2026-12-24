using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Metal;
using Serilog;

namespace Adamantium.Graphics.Metal;

/// <summary>The Metal device of a graphics card and what its render devices share.</summary>
internal sealed class MetalMainGraphicsDevice : MainGraphicsDevice
{
    private readonly HashSet<(string Effect, string Parameter)> _reportedUnbound = [];
    // One for the device itself and one for each work in the background.
    private readonly CountdownEvent _users = new(1);

    public MetalMainGraphicsDevice(Device device, GraphicsSettings settings) : base(settings)
    {
        DescriptorModel = DescriptorModel.Sets;
        IsDepthClampEnabled = true;
        IsDepthBiasClampEnabled = true;
        IsFillModeNonSolidEnabled = true;
        IsMultiDrawIndirectEnabled = true;
        MaxDrawIndirectCount = uint.MaxValue;
        IsMeshShaderEnabled = true;
        IsTaskShaderEnabled = true;

        Device = device;
        GraphicsAdapter = new MetalGraphicsAdapter(device);
        IsRayTracingEnabled = GraphicsAdapter.SupportsRayTracing;
        Residency = new MetalResidency(device);
        Queue = new MetalQueue(device, Residency);
        Queue.Failed += ReportLost;
        Releases = new MetalReleases(Queue, Residency);
        Asides = new MetalAsides(device, Queue, Releases);
        using (var descriptor = new CompilerDescriptor())
        {
            Compiler = device.NewCompiler(descriptor);
        }

        KnownStates = new MetalKnownStates(device);
        Samplers = new MetalSamplers(device);
        StandIns = new MetalStandIns(this);
        Blit = new MetalBlit(this);
        DepthClear = new MetalDepthClear(this);
        TextureTable = new MetalTextureTable(this);
        ResourceLoaderDevice = new MetalGraphicsDevice(this);
        EffectPassShaders = new EffectPassShaderCache(ResourceLoaderDevice);
    }

    public Device Device { get; }

    public override MetalGraphicsAdapter GraphicsAdapter { get; }

    public MetalResidency Residency { get; }

    public MetalQueue Queue { get; }

    public MetalReleases Releases { get; }

    public MetalAsides Asides { get; }

    public Compiler Compiler { get; }

    public MetalKnownStates KnownStates { get; }

    public MetalSamplers Samplers { get; }

    public MetalStandIns StandIns { get; }

    public MetalBlit Blit { get; }

    public MetalDepthClear DepthClear { get; }

    public MetalTextureTable TextureTable { get; }

    public override IDescriptorManager DescriptorManager => TextureTable;

    public override MetalGraphicsDevice ResourceLoaderDevice { get; }

    public override IEffectPassShaderCache EffectPassShaders { get; }

    /// <summary>The rings of frames in memory of the process that the surfaces show.</summary>
    public ImportedFrameRings ImportedFrameRings { get; } = new();

    public override ulong MemoryBlockBytes => Device.CurrentAllocatedSize;

    public override long ImageBytes => CountImageBytes();

    public override long StagingBytes => 0;

    public override MetalGraphicsDevice CreateRenderDevice()
    {
        var device = new MetalGraphicsDevice(this);
        Register(device);
        device.Disposing += (_, _) => Unregister(device);
        return device;
    }

    /// <summary>Memory of <paramref name="size"/> bytes that the processor writes and shaders read, refused while
    /// <see cref="MainGraphicsDevice.RefuseMemory"/> says.</summary>
    /// <exception cref="OutOfDeviceMemoryException">It is refused, or there is none left.</exception>
    public MetalMemory AllocateMemory(ulong size)
    {
        if (TakeRefusal())
        {
            throw new OutOfDeviceMemoryException($"Out of GPU memory: {size} bytes refused on purpose (RefuseMemory)");
        }

        return new MetalMemory(Device, Residency, Releases, size);
    }

    /// <summary>The process's own memory at <paramref name="address"/>, in whole pages, for the card to use in place.</summary>
    /// <exception cref="System.NotSupportedException">Metal does not take that memory.</exception>
    public MetalMemory ImportHostMemory(nuint address, ulong size) =>
        new(Device, Residency, Releases, address, size);

    /// <summary>A library of the shaders in <paramref name="source"/>, in Metal's language.</summary>
    public Library CompileLibrary(string name, string source)
    {
        // As a shader on Vulkan may: numbers that are no numbers stay so. A position marked invariant is one only when
        // asked for here too.
        using var options = new CompileOptions
        {
            MathMode = MathMode.Relaxed, LanguageVersion = LanguageVersion._4_0, PreserveInvariance = true
        };
        var library = Device.NewLibrary(source, options);
        library.Label = name;
        return library;
    }

    /// <summary>Runs <paramref name="work"/> too long for a frame on another thread; the device waits for it before it
    /// goes.</summary>
    public void RunInBackground(Action work)
    {
        _users.AddCount();
        Task.Run(() =>
        {
            try
            {
                work();
            }
            catch (Exception exception)
            {
                Log.Logger.Error(exception, "Work of the Metal device in the background failed");
            }
            finally
            {
                _users.Signal();
            }
        });
    }

    public override void WaitIdle()
    {
        Queue.Wait(Queue.Last);
        Releases.ReleaseDone();
    }

    /// <summary>Also gives back what the card has done with since: with nothing to draw, no work comes to do it.</summary>
    public override void ReleaseRetired()
    {
        base.ReleaseRetired();
        Releases.ReleaseDone();
    }

    public override void ReportLost() => ReportLost("It was reported lost.");

    /// <summary>Takes the device as lost for <paramref name="reason"/>.</summary>
    public void ReportLost(string reason) => ReportLost(() => $" {reason}");

    /// <summary>Logs, once for every effect of the name, that a parameter is not bound.</summary>
    public void ReportUnbound(string effect, string parameter)
    {
        lock (_reportedUnbound)
        {
            if (!_reportedUnbound.Add((effect, parameter)))
            {
                return;
            }
        }

        Log.Logger.Warning("{Effect}.{Parameter} is not bound to a live resource: the pass reads a stand-in.", effect,
            parameter);
    }

    protected override void Dispose(bool disposeManaged)
    {
        if (!disposeManaged)
        {
            return;
        }

        ShaderHotReload.Dispose();
        WaitIdle();
        DisposeRenderDevices();
        EffectPassShaders.Dispose();
        ResourceLoaderDevice.Dispose();
        FlushRetiredAfterIdle();
        TextureTable.Dispose();
        DepthClear.Dispose();
        Blit.Dispose();
        StandIns.Dispose();
        Samplers.Dispose();
        KnownStates.Dispose();
        _users.Signal();
        _users.Wait();
        _users.Dispose();
        Compiler.Dispose();
        WaitIdle();
        Releases.Dispose();
        Asides.Dispose();
        Queue.Dispose();
        Residency.Dispose();
        Device.Dispose();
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
