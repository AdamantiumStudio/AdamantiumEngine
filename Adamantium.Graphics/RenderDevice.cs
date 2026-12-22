using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.Graphics;

/// <summary>A render device of any back end: its drawing state, its resources and how they are made.</summary>
[ViewModel]
public abstract partial class RenderDevice : DisposableObject
{
    private readonly HashSet<GraphicsResource> _resources = [];
    private readonly object _resourcesLock = new();

    [Bindable] private PrimitiveType primitiveTopology;
    [Bindable] private IEffectPass currentEffectPass;

    public Guid DeviceId { get; } = Guid.NewGuid();

    protected abstract IGraphicsDevice Self { get; }

    public GraphicsPresenter Presenter { get; set; }

    public Color ClearColor { get; set; }

    public bool RasterizerDiscardEnabled { get; set; }

    public BlendEquation ColorBlendEquation { get; set; } = new(BlendingFactor.Zero, BlendingFactor.Zero,
        BlendingOperation.Add, BlendingFactor.Zero, BlendingFactor.Zero, BlendingOperation.Add);

    public BlendEquation[] TargetBlendEquations { get; set; }

    public bool ColorBlendEnabled { get; set; } = true;

    public ColorWriteMask ColorComponentFlags { get; set; } = ColorWriteMask.All;

    public bool LogicOperationsEnabled { get; set; }

    public LogicOperation LogicOperation { get; set; }

    public bool PrimitiveRestartEnable { get; set; }

    public MSAALevel MSAALevel { get; set; } = MSAALevel.None;

    public uint[] SampleMask { get; set; }

    public bool AlphaToCoverageEnable { get; set; }

    public FillMode PolygonMode { get; set; }

    public CullMode CullMode { get; set; } = CullMode.None;

    public WindingOrder FrontFace { get; set; } = WindingOrder.Clockwise;

    public bool IsWireFrame { get; set; }

    public float LineWidth { get; set; } = 1.0f;

    public uint PatchControlPoints { get; set; }

    public TessellationOrigin TessellationDomainOrigin { get; set; } = TessellationOrigin.UpperLeft;

    public bool DepthTestEnabled { get; set; } = true;

    public bool DepthWriteEnable { get; set; } = true;

    public CompareFunction DepthCompareFunction { get; set; } = CompareFunction.GreaterOrEqual;

    public bool DepthBoundsTestEnabled { get; set; }

    public bool DepthBiasEnabled { get; set; }

    public float DepthBiasConstantFactor { get; set; }

    public float DepthBiasSlopeFactor { get; set; }

    public float DepthBiasClamp { get; set; }

    public bool DepthClampEnable { get; set; }

    public bool StencilTestEnabled { get; set; }

    public CompareFunction StencilCompareOp { get; set; } = CompareFunction.Always;

    public StencilOperation StencilPassOp { get; set; } = StencilOperation.Unchanged;

    public uint StencilReference { get; set; }

    public uint StencilWriteMask { get; set; } = 0xFF;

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

    /// <summary>Lists <paramref name="resource"/> with the device it was made on.</summary>
    public void AddResource(GraphicsResource resource)
    {
        lock (_resourcesLock)
        {
            _resources.Add(resource);
        }
    }

    /// <summary>Takes <paramref name="resource"/>, disposed, off the list.</summary>
    public void RemoveResource(GraphicsResource resource)
    {
        lock (_resourcesLock)
        {
            _resources.Remove(resource);
        }
    }

    /// <summary>Adds the resources listed and not yet disposed to <paramref name="into"/>.</summary>
    public void CollectResources(List<GraphicsResource> into)
    {
        lock (_resourcesLock)
        {
            into.AddRange(_resources);
        }
    }

    /// <summary>A depth-stencil buffer of this device.</summary>
    public IDepthStencilBuffer CreateDepthBuffer(uint width, uint height, DepthFormat format, MSAALevel msaa,
        TextureAspects imageAspect = TextureAspects.Depth, string name = "") =>
        DepthStencilBuffer.New(Self, width, height, format, msaa, imageAspect, name);

    /// <summary>A render target of this device.</summary>
    public IRenderTarget CreateRenderTarget(uint width, uint height, MSAALevel msaa, SurfaceFormat format,
        TextureUsage usage = TextureUsage.CopySource, TextureLayout desiredLayout = TextureLayout.ColorTarget,
        string name = "") =>
        RenderTarget.New(Self, width, height, msaa, format, usage, desiredLayout, name);

    /// <summary>A texture of <paramref name="pixelData"/>.</summary>
    public ITexture CreateTexture(TextureDescription description, byte[] pixelData) =>
        Texture.CreateFrom(Self, description, pixelData);

    /// <summary>One texture whose array layers are <paramref name="layers"/>.</summary>
    public ITexture CreateTextureArray(TextureDescription description, IReadOnlyList<byte[]> layers) =>
        Texture.CreateArrayFrom(Self, description, layers);

    /// <summary>Disposes the resources still listed.</summary>
    protected void DisposeResources()
    {
        // A copy: a resource takes itself off the list as it is disposed.
        List<GraphicsResource> resources = [];
        CollectResources(resources);
        foreach (var resource in resources)
        {
            if (!resource.IsDisposed)
            {
                resource.Dispose();
            }
        }

        lock (_resourcesLock)
        {
            _resources.Clear();
        }
    }
}
