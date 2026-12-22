using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;

namespace Adamantium.Graphics.WebGpu;

/// <summary>A render device on WebGPU: its resources, and what it draws for one canvas or offscreen view.</summary>
[SupportedOSPlatform("browser")]
internal sealed partial class WebGpuGraphicsDevice : DisposableObject, IGraphicsDevice
{
    private readonly HashSet<GraphicsResource> _resources = [];

    public WebGpuGraphicsDevice(WebGpuMainGraphicsDevice mainDevice)
    {
        MainDevice = mainDevice;
    }

    public Guid DeviceId { get; } = Guid.NewGuid();

    public WebGpuMainGraphicsDevice MainDevice { get; }

    public GraphicsAdapter Adapter => MainDevice.GraphicsAdapter;

    public IDescriptorManager DescriptorManager => MainDevice.DescriptorManager;

    public ulong VideoMemorySize => Adapter.VideoMemorySize;

    public ISurfaceSharing SurfaceSharing { get; } = new WebGpuSurfaceSharing();

    public int ShaderCompileResultsVersion => 0;

    public int RegisteredResourceCount => _resources.Count;

    IMainGraphicsDevice IGraphicsDevice.MainDevice => MainDevice;

    /// <summary>Nothing to do: the shaders of the browser come compiled to its language.</summary>
    public void EnsureShadersCompiled()
    {
    }

    public void AddResource(GraphicsResource resource) => _resources.Add(resource);

    public void RemoveResource(GraphicsResource resource) => _resources.Remove(resource);

    public void CollectResources(List<GraphicsResource> into) => into.AddRange(_resources);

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
        new WebGpuTextureImplementation(MainDevice, texture);

    public IBufferImplementation CreateBufferImplementation(IBuffer buffer) =>
        new WebGpuBufferImplementation(MainDevice);

    public ITimelineImplementation CreateTimelineImplementation() => new WebGpuTimelineImplementation();

    public ITexture ImportSharedSurface(SharedSurfaceDescriptor descriptor) => SharedSurface.Import(this, descriptor);

    public void UpdateTextureRegions(ITexture texture, IReadOnlyList<TextureRegionUpdate> regions)
    {
        var target = texture.WebGpu;
        foreach (var region in regions)
        {
            if (target.SharesImageOfAnotherTexture)
            {
                throw new ArgumentException(
                    "A view of one level shares its image; write through the texture that owns it.", nameof(texture));
            }

            region.CheckFits(texture);
        }

        foreach (var region in regions)
        {
            target.Write(region);
        }
    }

    /// <summary>As <see cref="UpdateTextureRegions"/>: on WebGPU no write waits for the card.</summary>
    public void UploadFrameTexture(ITexture texture, IReadOnlyList<TextureRegionUpdate> regions)
    {
        UpdateTextureRegions(texture, regions);
        texture.Layout = TextureLayout.ShaderRead;
    }

    public GraphicsResult DeviceWaitIdle()
    {
        MainDevice.WaitIdle();
        return MainDevice.IsLost ? GraphicsResult.DeviceLost : GraphicsResult.Success;
    }

    public GraphicsResult WaitForFramesInFlight(ulong timeout) => GraphicsResult.Success;

    protected override void Dispose(bool disposeManagedResources)
    {
        base.Dispose(disposeManagedResources);
        foreach (var effect in MainDevice.ShaderHotReload.GetEffects(this))
        {
            effect.Dispose();
        }

        LeaveBrokenOffFrame();
        _framePages?.Dispose();
        _framePages = null;
        _constantPages?.Dispose();
        _constantPages = null;

        // A copy: a resource takes itself off the list as it is disposed.
        List<GraphicsResource> resources = [.. _resources];
        foreach (var resource in resources)
        {
            resource.Dispose();
        }

        _resources.Clear();
    }
}
