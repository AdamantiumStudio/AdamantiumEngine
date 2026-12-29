using System;
using System.Collections.Generic;
using System.Threading;
using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;

namespace Adamantium.Graphics.Metal;

/// <summary>A render device on Metal: its resources, and what it draws for one window or offscreen view.</summary>
internal sealed partial class MetalGraphicsDevice : DisposableObject, IGraphicsDevice
{
    private readonly Lock _resourcesLock = new();
    private readonly HashSet<GraphicsResource> _resources = [];

    public MetalGraphicsDevice(MetalMainGraphicsDevice mainDevice)
    {
        MainDevice = mainDevice;
        SurfaceSharing = new MetalSurfaceSharing(this);
        _vertexArguments = new MetalArguments(mainDevice.Device);
        _taskArguments = new MetalArguments(mainDevice.Device);
        _meshArguments = new MetalArguments(mainDevice.Device);
        _pixelArguments = new MetalArguments(mainDevice.Device);
        _computeArguments = new MetalArguments(mainDevice.Device);
        _blitArguments = new MetalArguments(mainDevice.Device);
    }

    public Guid DeviceId { get; } = Guid.NewGuid();

    public MetalMainGraphicsDevice MainDevice { get; }

    public GraphicsAdapter Adapter => MainDevice.GraphicsAdapter;

    public IDescriptorManager DescriptorManager => MainDevice.TextureTable;

    public ulong VideoMemorySize => Adapter.VideoMemorySize;

    public ISurfaceSharing SurfaceSharing { get; }

    public int ShaderCompileResultsVersion => 0;

    public int RegisteredResourceCount
    {
        get
        {
            lock (_resourcesLock)
            {
                return _resources.Count;
            }
        }
    }

    IMainGraphicsDevice IGraphicsDevice.MainDevice => MainDevice;

    /// <summary>Nothing to do: an effect's shaders are compiled as the effect is made.</summary>
    public void EnsureShadersCompiled()
    {
    }

    public void AddResource(GraphicsResource resource)
    {
        lock (_resourcesLock)
        {
            _resources.Add(resource);
        }
    }

    public void RemoveResource(GraphicsResource resource)
    {
        lock (_resourcesLock)
        {
            _resources.Remove(resource);
        }
    }

    public void CollectResources(List<GraphicsResource> into)
    {
        lock (_resourcesLock)
        {
            into.AddRange(_resources);
        }
    }

    public void AddToDeferDisposeQueue(IDisposable obj) => MainDevice.RetireResource(obj);

    public IDepthStencilBuffer CreateDepthBuffer(uint width, uint height, DepthFormat format, MSAALevel msaa,
        TextureAspects imageAspect = TextureAspects.Depth, string name = "") =>
        DepthStencilBuffer.New(this, width, height, format, msaa, imageAspect, name);

    public IRenderTarget CreateRenderTarget(uint width, uint height, MSAALevel msaa, SurfaceFormat format,
        TextureUsage usage = TextureUsage.CopySource, TextureLayout desiredLayout = TextureLayout.ColorTarget,
        string name = "") =>
        RenderTarget.New(this, width, height, msaa, format, usage, desiredLayout, name);

    public ITexture CreateTexture(TextureDescription description, byte[] pixelData) =>
        Texture.CreateFrom(this, description, pixelData);

    public ITexture CreateTextureArray(TextureDescription description, IReadOnlyList<byte[]> layers) =>
        Texture.CreateArrayFrom(this, description, layers);

    public ITextureImplementation CreateTextureImplementation(ITexture texture) =>
        new MetalTextureImplementation(MainDevice, texture);

    public IBufferImplementation CreateBufferImplementation(IBuffer buffer) => new MetalBufferImplementation(MainDevice);

    public IRayTracingGeometryImplementation CreateRayTracingGeometryImplementation()
    {
        RequireRays();
        return new MetalRayTracingGeometryImplementation(this);
    }

    public IRayTracingSceneImplementation CreateRayTracingSceneImplementation()
    {
        RequireRays();
        return new MetalRayTracingSceneImplementation(this);
    }

    public IDenoiserImplementation CreateDenoiserImplementation(in DenoiserDescription description)
    {
        if (!MainDevice.GraphicsAdapter.SupportsDenoising)
        {
            throw new NotSupportedException("This graphics card has no denoiser; SupportsDenoising says so.");
        }

        return new MetalDenoiserImplementation(this, description);
    }

    private void RequireRays()
    {
        if (!MainDevice.IsRayTracingEnabled)
        {
            throw new NotSupportedException("This graphics card traces no rays; IsRayTracingEnabled says so.");
        }
    }

    public ITimelineImplementation CreateTimelineImplementation() =>
        new MetalTimelineImplementation(MainDevice.Device, MainDevice.Releases);

    public ITexture ImportSharedSurface(SharedSurfaceDescriptor descriptor) => SharedSurface.Import(this, descriptor);

    public void UpdateTextureRegions(ITexture texture, IReadOnlyList<TextureRegionUpdate> regions)
    {
        CheckRegions(texture, regions);
        texture.Metal.Write(regions);
    }

    public GraphicsResult DeviceWaitIdle()
    {
        MainDevice.WaitIdle();
        return MainDevice.IsLost ? GraphicsResult.DeviceLost : GraphicsResult.Success;
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        LeaveBrokenOffFrame();
        base.Dispose(disposeManagedResources);
        foreach (var effect in MainDevice.ShaderHotReload.GetEffects(this))
        {
            effect.Dispose();
        }

        DisposeFrames();

        // A copy: a resource takes itself off the list as it is disposed.
        List<GraphicsResource> resources = [];
        CollectResources(resources);
        foreach (var resource in resources)
        {
            resource.Dispose();
        }

        _vertexArguments.Dispose();
        _taskArguments.Dispose();
        _meshArguments.Dispose();
        _pixelArguments.Dispose();
        _computeArguments.Dispose();
        _blitArguments.Dispose();
        _nextPass.Dispose();
    }

    private static void CheckRegions(ITexture texture, IReadOnlyList<TextureRegionUpdate> regions)
    {
        if (texture.Metal.SharesImageOfAnotherTexture)
        {
            throw new ArgumentException(
                "A view of one level shares its image; write through the texture that owns it.", nameof(texture));
        }

        foreach (var region in regions)
        {
            region.CheckFits(texture);
        }
    }
}
