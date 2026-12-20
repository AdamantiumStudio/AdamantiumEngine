using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.Core.Collections;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Extensions;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Effects;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Adamantium.Vulkan.Core;
using Adamantium.Vulkan.Core.Interop;
using QuantumBinding.Utils;
using Serilog;
using EffectTechnique = Adamantium.Graphics.Core.EffectsFramework.EffectTechnique;
using Semaphore = Adamantium.Vulkan.Core.Semaphore;
using Exception = System.Exception;
using Image = Adamantium.Vulkan.Core.Image;
using VkPrimitiveTopology = Adamantium.Vulkan.Core.PrimitiveTopology;

namespace Adamantium.Graphics;

[ViewModel]
public partial class VulkanGraphicsDevice : DisposableObject, IGraphicsDevice
{
    private object _locker = new object();
    private bool _withheld;
    private volatile bool _recordingFrame;
    private readonly Dictionary<IShader, ShaderEXT> _madeShaders = new(ReferenceEqualityComparer.Instance);
    public Guid DeviceId { get; private set; }

    private CommandBuffer[] commandBuffers;
    private uint _graphicsQueueIndex;
    private bool _holdsGraphicsQueue;

    private uint frame;
        
    [Bindable] private PrimitiveType primitiveTopology;
    [Bindable] private IEffectPass currentEffectPass;

    // -- Drawing States
        
    // Cached snapshots so SetDrawingState doesn't allocate a fresh array on every draw.
    private Viewport<float>[] viewportsArray = [];
    private Rectangle<int>[] scissorsArray = [];
    private int _originX;
    private int _originY;
    private Viewport[] _sentViewports = [];
    private Rect2D[] _sentScissors = [];

    // Dynamic-state cache: last value emitted per state, so a draw only re-emits what changed.
    // Invalidated (_stateInitialized=false) at BeginDraw - a fresh command buffer has undefined dynamic state.
    private bool _stateInitialized;

    // What the command buffer was last told, so unchanged viewport, scissor and blend state is not re-sent on every draw.
    private Viewport<float> _cViewport;
    private uint _cViewportCount;
    private Rectangle<int> _cScissor;
    private uint _cScissorCount;
    private BlendEquation _cBlendEq;
    private bool _cBlendEnable;
    private ColorWriteMask _cWriteMask;
    private bool _cBlendKnown;
    private readonly ColorBlendEquationEXT _blendEquation = new();
    private ColorBlendEquationEXT[] _targetEquations = [];
    private Adamantium.Vulkan.Core.Interop.VkBool32[] _targetEnables = [];
    private ColorComponentFlagBits[] _targetMasks = [];
    private VkSampleMask[] _vulkanSampleMask = [];

    private VkSampleMask[] VulkanSampleMask()
    {
        var mask = SampleMask;
        if (mask == null) return null;
        if (_vulkanSampleMask.Length != mask.Length) _vulkanSampleMask = new VkSampleMask[mask.Length];
        for (var i = 0; i < mask.Length; i++) _vulkanSampleMask[i] = mask[i];
        return _vulkanSampleMask;
    }

    private static ColorBlendEquationEXT Write(BlendEquation from, ColorBlendEquationEXT into)
    {
        into.SrcColorBlendFactor = (BlendFactor)from.SourceColor;
        into.DstColorBlendFactor = (BlendFactor)from.DestinationColor;
        into.ColorBlendOp = (BlendOp)from.ColorOperation;
        into.SrcAlphaBlendFactor = (BlendFactor)from.SourceAlpha;
        into.DstAlphaBlendFactor = (BlendFactor)from.DestinationAlpha;
        into.AlphaBlendOp = (BlendOp)from.AlphaOperation;
        return into;
    }

    private static bool IsStripTopology(PrimitiveType topology)
        => topology == PrimitiveType.LineStrip || topology == PrimitiveType.TriangleStrip
            || topology == PrimitiveType.TriangleFan || topology == PrimitiveType.LineStripWithAdjacency
            || topology == PrimitiveType.TriangleStripWithAdjacency;
    private readonly List<VertexLayout> _vertexLayouts = [];
    private VertexLayout _vertexLayout;
    private VertexLayout _cVertexLayout;
    private Adamantium.Vulkan.Core.Buffer[] _vertexBuffers = new Adamantium.Vulkan.Core.Buffer[4];
    private int _vertexBufferCount;
    private VertexLayout _vertexBuffersLayout;
    private bool _cRasterizerDiscard;
    private PrimitiveType _cTopology;
    private bool _isTessellating;
    private uint _inputPatchSize;
    private bool _isMeshShaderBound;
    private uint _cPatchControlPoints;
    private TessellationOrigin _cDomainOrigin;
    private bool _isTessellationKnown;
    private bool _isTaskShaderBound;
    private bool _cPrimitiveRestart;
    private MSAALevel _cMsaa;
    private bool _cAlphaToCoverage;
    private FillMode _cPolygonMode;
    private float _cLineWidth;
    private CullMode _cCullMode;
    private WindingOrder _cFrontFace;
    private bool _cDepthWrite;
    private bool _cDepthTest;
    private CompareFunction _cDepthCompare;
    private bool _cDepthBounds;
    private bool _cDepthBias;
    private float _cDepthBiasConstant;
    private float _cDepthBiasSlope;
    private float _cDepthBiasClamp;
    private bool _depthBiasKnown;
    private bool _cDepthClamp;
    private const StencilFaceFlagBits BothStencilFaces = StencilFaceFlagBits.FrontAndBack;
    private bool _cStencilTest;
    private bool _cLogicOp;
        
    // --- End of drawing states

    private IRenderTarget[] renderTargets;
    private IDepthStencilBuffer depthBuffer;
    // The depth buffer of many samples resolved, as each rendering into it ends, into depthResolvedInto - set by
    // ResolveDepthInto for the frame - and whether a rendering resolving it has begun since.
    private IDepthStencilBuffer depthResolvedFrom;
    private IDepthStencilBuffer depthResolvedInto;
    private bool depthResolveBegun;

    public Device LogicalDevice => MainDevice?.LogicalDevice;
    public GraphicsAdapter Adapter => VulkanInstance?.MainGraphicsAdapter;

    public GraphicsPresenter Presenter { get; set; }

    public Queue GraphicsQueue { get; private set; }
    public object GraphicsQueueLock { get; private set; }
    public IRenderTarget CurrentRenderTarget { get; private set; }
    public IDepthStencilBuffer CurrentDepthStencilBuffer { get; private set; }

    internal VulkanInstance VulkanInstance => MainDevice?.VulkanInstance;

    // Per-frame extra GPU sync registered by shared-surface producers/consumers, merged into the next Submit on
    // top of the swapchain semaphores and cleared afterwards. Timeline values are 0 for binary semaphores.
    private readonly System.Collections.Generic.List<Semaphore> _extraWaitSemaphores = new();
    private readonly System.Collections.Generic.List<PipelineStageFlagBits2> _extraWaitStages = new();
    private readonly System.Collections.Generic.List<ulong> _extraWaitValues = new();
    private readonly System.Collections.Generic.List<Semaphore> _extraSignalSemaphores = new();
    private readonly System.Collections.Generic.List<ulong> _extraSignalValues = new();

    /// <summary>Register a semaphore the next <see cref="Submit"/> must wait on (timelineValue=0 for binary).</summary>
    public void AddWaitSemaphore(Semaphore semaphore, PipelineStageFlagBits2 stage, ulong timelineValue = 0)
    {
        _extraWaitSemaphores.Add(semaphore);
        _extraWaitStages.Add(stage);
        _extraWaitValues.Add(timelineValue);
    }

    /// <summary>Register a semaphore the next <see cref="Submit"/> must signal (timelineValue=0 for binary).</summary>
    public void AddSignalSemaphore(Semaphore semaphore, ulong timelineValue = 0)
    {
        _extraSignalSemaphores.Add(semaphore);
        _extraSignalValues.Add(timelineValue);
    }

    public Semaphore CreateTimelineSemaphore() =>
        LogicalDevice.CreateSemaphore(new SemaphoreCreateInfo
        {
            PNext = new SemaphoreTypeCreateInfo { SemaphoreType = SemaphoreType.Timeline, InitialValue = 0 }
        });

    public ulong TimelineValueOf(Semaphore timeline)
    {
        LogicalDevice.GetSemaphoreCounterValue(timeline, out var value);
        return value;
    }
        
    private readonly HashSet<GraphicsResource> _graphicsResources = new HashSet<GraphicsResource>();
    private readonly object _graphicsResourcesLock = new();

    private VulkanGraphicsDevice(MainGraphicsDevice mainDevice, GraphicsDeviceType deviceType)
    {
        if (deviceType == GraphicsDeviceType.ResourceLoader)
        {
            CreateResourceLoadingDevice(mainDevice);
        }
        else
        {
            CreateRenderDevice(mainDevice);
        }
    }

    private void CreateResourceLoadingDevice(MainGraphicsDevice mainDevice)
    {
        MainDevice = mainDevice;
        DeviceType = GraphicsDeviceType.ResourceLoader;
        DeviceId = Guid.NewGuid();
        MaxFramesInFlight = 1;
        InitializeResourceLoadingDevice();
        Log.Logger.Debug($"Resource loader device created. Id: {DeviceId}");
    }

    private void CreateRenderDevice(MainGraphicsDevice mainDevice)
    {
        MainDevice = mainDevice;
        DeviceType = GraphicsDeviceType.Rendering;
        DeviceId = Guid.NewGuid();

        EnableDynamicRendering = mainDevice.EnableDynamicRendering;

        MaxFramesInFlight = mainDevice.BuffersCount;
        InitializeRenderDevice();
        InitializePipeline();
        DescriptorManager = mainDevice.DescriptorManager;

        // The per-frame constant-buffer arena stays per render device: devices render concurrently (parallel universes)
        // and cycle frames independently, so this can't be shared.
        _dynamicBufferPools = new EffectPass.DynamicBufferPool[MaxFramesInFlight];
        for (int i = 0; i < MaxFramesInFlight; i++)
        {
            _dynamicBufferPools[i] = new EffectPass.DynamicBufferPool(this);
        }

        Log.Logger.Debug($"Primary render device created. Id: {DeviceId}");

        SampleMask = [0xF];
    }

    private void InitializePipeline()
    {
        Sampler = SamplerStates.Default;
            
        ClearColor = Colors.CornflowerBlue;
    }

    public GraphicsDeviceType DeviceType { get; private set; }

    public bool IsPrimaryDevice => DeviceType == GraphicsDeviceType.Rendering;
        
    public bool IsResourceLoaderDevice => DeviceType == GraphicsDeviceType.ResourceLoader;
        
    public bool EnableDynamicRendering { get; private set; }

    public CommandPool GraphicsCommandPool { get; private set; }
    public CommandPool TransferCommandPool { get; private set; }
    internal Semaphore[] ImageAvailableSemaphores { get; private set; }
    internal Semaphore[] RenderFinishedSemaphores { get; private set; }
    internal Fence[] InFlightFences { get; private set; }

    public uint CurrentFrame => frame;
    
    public IDescriptorManager DescriptorManager { get; private set; }

    // Per render device: the transient per-frame constant-buffer arena (see CreateRenderDevice for why it's not shared).
    private EffectPass.DynamicBufferPool[] _dynamicBufferPools;
    public EffectPass.DynamicBufferPool CurrentBufferPool =>
        _asideConstants ?? _recording?.Constants ?? _dynamicBufferPools[CurrentFrame];

    public uint MaxFramesInFlight { get; private set; }

    public double LastFenceWaitMs { get; private set; }

    public ulong FrameTicket { get; private set; }

    public MainGraphicsDevice MainDevice { get; private set; }
    
    public Fence GetCurrentFence()
    {
        return InFlightFences[CurrentFrame];
    }

    public Semaphore GetRenderFinishedSemaphore()
    {
        return RenderFinishedSemaphores[CurrentFrame];
    }

    public IDepthStencilBuffer CreateDepthBuffer(
        uint width, 
        uint height, 
        DepthFormat format, 
        MSAALevel msaa,
        TextureAspects imageAspect = TextureAspects.Depth,
        string name = "")
    {
        return DepthStencilBuffer.New(this, width, height, format, msaa, imageAspect, name);
    }

    public IRenderTarget CreateRenderTarget(
        uint width,
        uint height,
        MSAALevel msaa, SurfaceFormat format,
        TextureUsage usage = TextureUsage.CopySource,
        TextureLayout desiredLayout = TextureLayout.ColorTarget,
        string name = "")
    {
        return RenderTarget.New(this, width, height, msaa, format, usage, desiredLayout, name);
    }

    public ITexture CreateTexture(TextureDescription description, byte[] pixelData)
    {
        return Texture.CreateFrom(this, description, pixelData);
    }

    public ITexture CreateTextureArray(TextureDescription description, IReadOnlyList<byte[]> layers)
    {
        return Texture.CreateArrayFrom(this, description, layers);
    }

    public void UpdateTextureRegions(ITexture texture, IReadOnlyList<TextureRegionUpdate> regions)
    {
        if (regions.Count == 0)
        {
            return;
        }

        var pixelSize = texture.SurfaceFormat.SizeInBytes;
        var total = 0;
        foreach (var region in regions)
        {
            CheckRegion(texture, region, pixelSize);
            total += region.Pixels.Length;
        }

        var data = new byte[total];
        var copies = new BufferImageCopy[regions.Count];
        var offset = 0;
        for (var i = 0; i < regions.Count; i++)
        {
            var region = regions[i];
            region.Pixels.Span.CopyTo(data.AsSpan(offset));
            copies[i] = new BufferImageCopy
            {
                BufferOffset = (ulong)offset,
                BufferRowLength = region.Width,
                BufferImageHeight = region.Height,
                ImageSubresource = new ImageSubresourceLayers
                {
                    AspectMask = ImageAspectFlagBits.ColorBit,
                    MipLevel = region.Level,
                    BaseArrayLayer = region.Layer,
                    LayerCount = 1,
                },
                ImageOffset = new Offset3D { X = region.X, Y = region.Y, Z = 0 },
                ImageExtent = new Extent3D { Width = region.Width, Height = region.Height, Depth = 1 },
            };
            offset += region.Pixels.Length;
        }

        using var staging = Buffer.New(this, data, BufferUsageFlags.TransferSrc,
            MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent);
        var commandBuffer = BeginSingleTimeCommand();
        var before = (ImageLayout)texture.Layout;
        var restored = before is ImageLayout.Undefined or ImageLayout.Preinitialized
            ? ImageLayout.ShaderReadOnlyOptimal
            : before;
        RecordImageMemoryBarrier(commandBuffer, texture, AccessFlagBits2.MemoryWriteBit,
            AccessFlagBits2.TransferWriteBit, before, ImageLayout.TransferDstOptimal,
            PipelineStageFlagBits2.AllCommandsBit, PipelineStageFlagBits2.AllTransferBit, 0, ~0U);
        commandBuffer.CopyBufferToImage(staging, texture.GetImage(), ImageLayout.TransferDstOptimal,
            (uint)copies.Length, copies);
        RecordImageMemoryBarrier(commandBuffer, texture, AccessFlagBits2.TransferWriteBit,
            AccessFlagBits2.MemoryReadBit | AccessFlagBits2.MemoryWriteBit, ImageLayout.TransferDstOptimal, restored,
            PipelineStageFlagBits2.AllTransferBit, PipelineStageFlagBits2.AllCommandsBit, 0, ~0U);
        EndSingleTimeCommand(commandBuffer);
    }

    /// <summary>Throws unless <paramref name="region"/> fits <paramref name="texture"/> with pixels of
    /// <paramref name="pixelSize"/> bytes.</summary>
    // inPlanes: the caller copies each of an NV12 region's planes - its pixels Y' rows then CbCr rows, its edges even.
    internal static void CheckRegion(ITexture texture, TextureRegionUpdate region, int pixelSize, bool inPlanes = false)
    {
        var planar = texture.SurfaceFormat.PlaneCount > 1;
        if (planar && (!inPlanes || texture.SurfaceFormat.Value != Format.G8_B8R8_2PLANE_420_UNORM))
        {
            throw new NotSupportedException($"A texture of {texture.SurfaceFormat} takes no regions here: its planes do not.");
        }

        if (planar && (region.X % 2 != 0 || region.Y % 2 != 0 || region.Width % 2 != 0 || region.Height % 2 != 0))
        {
            throw new ArgumentException(
                $"{region.Width}x{region.Height} at ({region.X}, {region.Y}) of NV12: its color is one to 2 by 2 pixels, " +
                "so a region's edges are even.", nameof(region));
        }

        if (texture.ImageAspect != TextureAspects.Color)
        {
            throw new NotSupportedException($"Only color textures take regions; this one is {texture.ImageAspect}.");
        }

        if (!planar && texture.SurfaceFormat.IsCompressed)
        {
            throw new NotSupportedException($"A compressed texture ({texture.SurfaceFormat}) takes no regions of texels.");
        }

        if (texture is Texture { SharesItsImage: true })
        {
            throw new ArgumentException("A view of one level shares its image; write through the texture that owns it.",
                nameof(texture));
        }

        var range = texture.Info.SubresourceRange;
        var layers = Math.Max(1u, range.LayerCount);
        var levels = Math.Max(1u, range.LevelCount);
        if (region.Layer >= layers || region.Level >= levels)
        {
            throw new ArgumentOutOfRangeException(nameof(region),
                $"Layer {region.Layer}, level {region.Level} is not in a texture of {layers} layers and {levels} levels.");
        }

        var levelWidth = Math.Max(1u, texture.Width >> (int)region.Level);
        var levelHeight = Math.Max(1u, texture.Height >> (int)region.Level);
        if (region.X < 0 || region.Y < 0 || region.Width == 0 || region.Height == 0 ||
            region.X + region.Width > levelWidth || region.Y + region.Height > levelHeight)
        {
            throw new ArgumentOutOfRangeException(nameof(region),
                $"{region.Width}x{region.Height} at ({region.X}, {region.Y}) does not fit level {region.Level} ({levelWidth}x{levelHeight}).");
        }

        if (planar && region.Pixels.Length != (long)region.Width * region.Height * 3 / 2)
        {
            throw new ArgumentException(
                $"{region.Pixels.Length} bytes given for {region.Width}x{region.Height} pixels of NV12, which take " +
                $"{(long)region.Width * region.Height * 3 / 2}: Y' rows, then CbCr rows.", nameof(region));
        }

        if (!planar && region.Pixels.Length != (long)region.Width * region.Height * pixelSize)
        {
            throw new ArgumentException(
                $"{region.Pixels.Length} bytes given for {region.Width}x{region.Height} pixels of {pixelSize} bytes.",
                nameof(region));
        }
    }

    public ITexture ImportSharedSurface(SharedSurfaceDescriptor descriptor)
    {
        return SharedSurface.Import(this, descriptor);
    }

    public ITexture CreateTextureFromImage(Image image, 
        uint width, 
        uint height, 
        MSAALevel msaa, 
        SurfaceFormat format,
        TextureUsage usage = TextureUsage.CopySource,
        TextureLayout desiredLayout = TextureLayout.ColorTarget,
        string name = "")
    {
        var description = new TextureDescription
        {
            Width = width,
            Height = height,
            Depth = 1,
            Dimension = TextureDimension.Texture2D,
            ArrayLayers = 1,
            Usage = usage,
            Format = format,
            DesiredImageLayout = desiredLayout,
            ImageTiling = TextureTiling.Optimal,
            MipLevels = 1,
            SharingMode = TextureSharing.Exclusive,
            ImageAspect = TextureAspects.Color,
            Samples = msaa
        };
        return Texture.CreateFrom(this, image, description, usage, name);
    }

    public SurfaceKHR GetOrCreateSurface(PresentationParameters parameters)
    {
        return VulkanInstance.GetOrCreateSurface(parameters);
    }

    public void ReleaseSurface(IntPtr outputHandle)
    {
        VulkanInstance.ReleaseSurface(outputHandle);
    }

    public bool CanPresent { get; private set; }
        
    public Color ClearColor { get; set; }
        
    public SamplerState Sampler { get; set; }

    public bool RasterizerDiscardEnabled { get; set; }

    public BlendEquation ColorBlendEquation { get; set; } = new(BlendingFactor.Zero, BlendingFactor.Zero,
        BlendingOperation.Add, BlendingFactor.Zero, BlendingFactor.Zero, BlendingOperation.Add);

    public BlendEquation[] TargetBlendEquations { get; set; }

    public bool PrimitiveRestartEnable { get; set; }

    public MSAALevel MSAALevel { get; set; } = MSAALevel.None;
        
    public bool AlphaToCoverageEnable { get; set; }
        
    public FillMode PolygonMode { get; set; }

    public CullMode CullMode { get; set; } = CullMode.None;

    public bool IsWireFrame { get; set; }

    public uint[] SampleMask { get; set; }

    public Single LineWidth { get; set; } = 1.0f;

    public WindingOrder FrontFace { get; set; } = WindingOrder.Clockwise;

    public uint PatchControlPoints { get; set; }

    public TessellationOrigin TessellationDomainOrigin { get; set; } = TessellationOrigin.UpperLeft;

    public bool DepthTestEnabled { get; set; } = true;

    public bool DepthWriteEnable { get; set; } = true;

    /// <summary>How a fragment's depth is tested against the buffer's: by default the nearer passes - depth is reversed,
    /// the near plane at 1 and the far at 0, so nearer is greater.</summary>
    public CompareFunction DepthCompareFunction { get; set; } = CompareFunction.GreaterOrEqual;

    public bool DepthBoundsTestEnabled { get; set; } = false;
        
    public bool DepthBiasEnabled { get; set; } = false;

    public float DepthBiasConstantFactor { get; set; }

    public float DepthBiasSlopeFactor { get; set; }

    public float DepthBiasClamp { get; set; }

    public bool DepthClampEnable { get; set; } = false;
        
    public bool StencilTestEnabled { get; set; } = false;

    /// <summary>Stencil comparison, reference, and what a passing fragment writes back - for marking COVERAGE: one pass
    /// stamps where it drew, a later pass tests against it.</summary>
    public CompareFunction StencilCompareOp { get; set; } = CompareFunction.Always;

    public StencilOperation StencilPassOp { get; set; } = StencilOperation.Unchanged;

    public uint StencilReference { get; set; }

    public uint StencilWriteMask { get; set; } = 0xFF;

    /// <summary>Is there a depth attachment to borrow at all? Without one the caller draws the plain single-pass way.</summary>
    public bool HasDepthAttachment => depthBuffer != null;

    /// <summary>Resets DEPTH ONLY (the stencil, which carries the instanced fills' coverage marks, is untouched) inside
    /// one rectangle of the attachment, mid-pass. A draw that borrows depth as scratch - the strokes' union coverage -
    /// uses this to start from a known <paramref name="depth"/> over its own bounds, instead of assuming what the rest of
    /// the frame left there. That assumption is what made the first version of this a frame-wide change. The rectangle is
    /// in the coordinates scissors are given in, so it is moved by <see cref="TargetOrigin"/> like them. By default the
    /// farthest a scene's depth has: 0, the depth being reversed.</summary>
    public void ClearDepthInRect(Rectangle<int> area, float depth = 0f)
    {
        if (depthBuffer == null || area.Width <= 0 || area.Height <= 0) return;
        var rect = new Rect2D
        {
            Offset = new Offset2D { X = area.X - _originX, Y = area.Y - _originY },
            Extent = new Extent2D { Width = (uint)area.Width, Height = (uint)area.Height }
        };

        if (!ClampToRenderArea(ref rect)) return;

        var attachment = new ClearAttachment
        {
            AspectMask = ImageAspectFlagBits.DepthBit,
            ClearValue = new ClearValue { DepthStencil = new ClearDepthStencilValue { Depth = depth, Stencil = 0 } }
        };
        if (_hashing)
        {
            Hash(0xC1EA);
            Hash(BitConverter.SingleToUInt32Bits(depth));
            HashScissor(rect);
            if (_swallowing) return;
        }

        var clearRect = new ClearRect { Rect = rect, BaseArrayLayer = 0, LayerCount = 1 };
        CurrentCommandBuffer.ClearAttachments(1, new[] { attachment }, 1, new[] { clearRect });
    }

    // A clear rect outside the render area is invalid use; callers only know the viewport, so it is cut here. False: nothing
    // is left to clear.
    private bool ClampToRenderArea(ref Rect2D rect)
    {
        if (renderTargets is not { Length: > 0 }) return false;

        var limitX = (int)renderTargets[0].Width;
        var limitY = (int)renderTargets[0].Height;
        var left = Math.Clamp(rect.Offset.X, 0, limitX);
        var top = Math.Clamp(rect.Offset.Y, 0, limitY);
        var right = Math.Clamp(rect.Offset.X + (int)rect.Extent.Width, left, limitX);
        var bottom = Math.Clamp(rect.Offset.Y + (int)rect.Extent.Height, top, limitY);
        if (right == left || bottom == top) return false;

        rect = new Rect2D
        {
            Offset = new Offset2D { X = left, Y = top },
            Extent = new Extent2D { Width = (uint)(right - left), Height = (uint)(bottom - top) }
        };
        return true;
    }

    public bool LogicOperationsEnabled { get; set; } = false;
        
    public LogicOperation LogicOperation { get; set; }
        
    public bool ColorBlendEnabled { get; set; } = true;

    public ColorWriteMask ColorComponentFlags { get; set; } = ColorWriteMask.All;

    // A COPY, from the array the setter fills. The tracking collections these came from were written on every
    // SetViewports/SetScissors and read by nobody.
    public Viewport<float>[] Viewports => viewportsArray.ToArray();

    public Rectangle<int>[] Scissors => scissorsArray.ToArray();

    public bool CommandBufferStarted { get; private set; }

    public CommandBuffer CurrentCommandBuffer => _swallowing
        ? throw new InvalidOperationException("Nothing may be sent to a command buffer while a fingerprint is taken.")
        // An aside compute is recorded innermost - in a recording too - so its own buffer wins.
        : _asideCommands ?? _recording?.Buffer ?? commandBuffers[CurrentFrame];

    private void InitializeRenderDevice()
    {
        CreateCommandPool();
        CreateCommandBuffers();
        CreateSyncObjects();
    }

    private void InitializeResourceLoadingDevice()
    {
        CreateCommandPool();
        CreateCommandBuffers();
    }

    public void AddResource(GraphicsResource resource)
    {
        lock (_graphicsResourcesLock)
        {
            _graphicsResources.Add(resource);
        }
    }

    public void RemoveResource(GraphicsResource resource)
    {
        lock (_graphicsResourcesLock)
        {
            _graphicsResources.Remove(resource);
        }
    }

    public void CollectResources(List<GraphicsResource> into)
    {
        lock (_graphicsResourcesLock)
        {
            into.AddRange(_graphicsResources);
        }
    }

    /// <summary>Number of live (registered) graphics resources. Used by leak regression tests.</summary>
    public int RegisteredResourceCount
    {
        get
        {
            lock (_graphicsResourcesLock)
            {
                return _graphicsResources.Count;
            }
        }
    }

    /// <summary>Hand a GPU resource over for disposal. Held by the LOGICAL device (see
    /// <see cref="MainGraphicsDevice.RetireResource"/>) until every drawing wrapper has retired the frames it had in
    /// flight - the wrappers share one VkDevice and share resources, so this device's own fences prove too little.</summary>
    public void AddToDeferDisposeQueue(IDisposable obj)
    {
        MainDevice.RetireResource(obj);
    }

    public ulong UploadFrameData<T>(ReadOnlySpan<T> data) where T : unmanaged
    {
        var bytes = (ulong)(data.Length * Unsafe.SizeOf<T>());
        var (page, offset) = CurrentBufferPool.Allocate(Math.Max(bytes, 16), 16);
        page.SetData(data, (uint)offset);
        return page.GetDeviceAddress() + offset;
    }

    public void UploadFrameTexture(ITexture texture, IReadOnlyList<TextureRegionUpdate> regions)
    {
        if (regions.Count == 0)
        {
            return;
        }

        RefuseWhileIssuingAside(nameof(UploadFrameTexture));
        var pixelSize = texture.SurfaceFormat.SizeInBytes;
        if (pixelSize <= 0)
        {
            throw new NotSupportedException($"A texel of {texture.SurfaceFormat} is of no size known to write.");
        }

        ulong total = 0;
        foreach (var region in regions)
        {
            CheckRegion(texture, region, pixelSize);
            total += (ulong)region.Pixels.Length;
        }

        // Every region in one stretch of the frame's pages, each at a multiple of the texel's size and of 4, as Vulkan
        // has a copy start - 12 or 6 bytes too, not a power of two the pool aligns to.
        var step = (ulong)(pixelSize % 4 == 0 ? pixelSize : pixelSize % 2 == 0 ? pixelSize * 2 : pixelSize * 4);
        var (page, start) = CurrentBufferPool.Allocate(total + (ulong)regions.Count * step, 16);
        var copies = new BufferImageCopy[regions.Count];
        var offset = (start + step - 1) / step * step;
        for (var i = 0; i < regions.Count; i++)
        {
            var region = regions[i];
            page.SetData(region.Pixels.Span, (uint)offset);
            copies[i] = new BufferImageCopy
            {
                BufferOffset = offset,
                BufferRowLength = region.Width,
                BufferImageHeight = region.Height,
                ImageSubresource = new ImageSubresourceLayers
                {
                    AspectMask = ImageAspectFlagBits.ColorBit,
                    MipLevel = region.Level,
                    BaseArrayLayer = region.Layer,
                    LayerCount = 1,
                },
                ImageOffset = new Offset3D { X = region.X, Y = region.Y, Z = 0 },
                ImageExtent = new Extent3D { Width = region.Width, Height = region.Height, Depth = 1 },
            };
            offset = (offset + (ulong)region.Pixels.Length + step - 1) / step * step;
        }

        // Kept as it was, whatever layout it is in and whoever read it last - a region updated leaves the rest whole.
        var commandBuffer = CurrentCommandBuffer;
        RecordImageMemoryBarrier(commandBuffer, texture, AccessFlagBits2.MemoryReadBit | AccessFlagBits2.MemoryWriteBit,
            AccessFlagBits2.TransferWriteBit, (ImageLayout)texture.Layout, ImageLayout.TransferDstOptimal,
            PipelineStageFlagBits2.AllCommandsBit, PipelineStageFlagBits2.AllTransferBit, 0, ~0U);
        commandBuffer.CopyBufferToImage(page, texture.GetImage(), ImageLayout.TransferDstOptimal, (uint)copies.Length,
            copies);
        RecordImageMemoryBarrier(commandBuffer, texture, AccessFlagBits2.TransferWriteBit, AccessFlagBits2.ShaderReadBit,
            ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal, PipelineStageFlagBits2.AllTransferBit,
            PipelineStageFlagBits2.AllCommandsBit, 0, ~0U);
        texture.Layout = TextureLayout.ShaderRead;
    }

    public IEffectResourceLinker CreateEffectResourceLinker()
    {
        return DescriptorManager is IDescriptorHeapManager heap
            ? new HeapEffectResourceLinker(heap)
            : new SetsEffectResourceLinker((DescriptorSetManager)DescriptorManager);
    }

    public IEffectPass CreateEffectPass(Logger logger, Effect effect, EffectTechnique technique, EffectData.Pass pass, string name)
    {
        return DescriptorManager is IDescriptorHeapManager
            ? new HeapEffectPass(this, logger, effect, technique, pass, name)
            : new SetsEffectPass(this, logger, effect, technique, pass, name);
    }

    public IEffectPassShaders CreateEffectPassShaders(EffectData data, EffectData.Pass pass, string effectName,
        string techniqueName, string passName, YCbCrConversion[] conversions)
    {
        return MainDevice.DescriptorModel == DescriptorModel.Sets
            ? new SetsEffectPassShaders(this, data, pass, effectName, techniqueName, passName, conversions)
            : new HeapEffectPassShaders(this, data, pass, effectName, techniqueName, passName, conversions);
    }

    // Which pass shaders the CURRENT command buffer already has bound. A pass applied again for the next draw of the same
    // material rebound the same handles, stage by stage, through a marshaled call each - and a frame is mostly runs of
    // the same material. Cleared with the rest of the dynamic state at BeginDraw, because a fresh command buffer has none
    // of it.
    private object _boundShaderPass;

    // An execute left the blend lost on drivers that need a draw without it first (DrawUnblendedOnce).
    private bool _blendLostByExecute;

    /// <summary>Are these shaders of a pass already bound to the current command buffer?</summary>
    public bool ShadersBoundFor(object shaders) => _stateInitialized && ReferenceEquals(_boundShaderPass, shaders);

    /// <summary>Remember that these shaders of a pass are now bound.</summary>
    public void ShadersBound(object shaders) => _boundShaderPass = shaders;

    public void BindShader(CommandBuffer cmd, ShaderStages stage, IShader shader)
    {
        cmd.BindShadersEXT(1, (ShaderStageFlagBits)stage, shader == null ? null : HandleOf(shader));
    }

    public void BindShaders(CommandBuffer cmd, ShaderStages[] stages, IShader[] shaders)
    {
        if (stages.Length != shaders.Length)
        {
            throw new ArgumentException("Every stage needs its shader, or null for none.", nameof(shaders));
        }

        var handles = ArrayPool<ShaderEXT>.Shared.Rent(shaders.Length);
        try
        {
            for (var i = 0; i < shaders.Length; i++)
            {
                handles[i] = shaders[i] == null ? null : HandleOf(shaders[i]);
            }

            cmd.BindShadersEXT((uint)stages.Length, MemoryMarshal.Cast<ShaderStages, ShaderStageFlagBits>(stages),
                handles.AsSpan(0, shaders.Length));
        }
        finally
        {
            ArrayPool<ShaderEXT>.Shared.Return(handles, clearArray: true);
        }
    }

    private static void BindShaders(CommandBuffer cmd, ShaderStageFlagBits[] stages, ShaderEXT[] shaders)
    {
        cmd.BindShadersEXT((uint)stages.Length, stages, shaders);
    }

    /// <summary>Binds a pass's stages on the buffer draws go to now - or, while a fingerprint is taken, only counts them
    /// into it. <paramref name="inputPatchSize"/>: how many control points its hull shader reads a patch of, 0 for any.
    /// </summary>
    public unsafe void BindShaders(ShaderStageFlagBits[] stages, ShaderEXT[] shaders, uint inputPatchSize)
    {
        _inputPatchSize = inputPatchSize;
        _isTessellating = false;
        _isMeshShaderBound = false;
        _isTaskShaderBound = false;
        for (var i = 0; i < stages.Length; i++)
        {
            _isTessellating |= stages[i] == ShaderStageFlagBits.TessellationControlBit && shaders[i] != null;
            _isMeshShaderBound |= stages[i] == ShaderStageFlagBits.MeshBitExt && shaders[i] != null;
            _isTaskShaderBound |= stages[i] == ShaderStageFlagBits.TaskBitExt && shaders[i] != null;
        }

        if (_hashing)
        {
            for (var i = 0; i < stages.Length; i++)
            {
                Hash((ulong)stages[i]);
                HashHandle(shaders[i] == null ? null : shaders[i].NativePointer);
            }

            if (_swallowing) return;
        }

        BindShaders(CurrentCommandBuffer, stages, shaders);
    }

    /// <summary>Sends push data on the buffer draws go to now, unless a fingerprint is being taken.</summary>
    public void PushData(PushDataInfoEXT info)
    {
        if (_swallowing) return;

        CurrentCommandBuffer.PushDataEXT(info);
    }

    // Serializes shader creation for parallel callers such as the test runner; static because all render devices share
    // one VkDevice and one cache folder.
    private static readonly object ShaderCreateLock = new();

    public IShader CreateShader(ShaderDescription description)
    {
        var info = new ShaderCreateInfoEXT
        {
            Flags = description.WithoutTaskShader ? ShaderCreateFlagBitsEXT.NoTaskShaderBitExt : 0,
            Stage = (ShaderStageFlagBits)description.Stage,
            NextStage = (ShaderStageFlagBits)description.NextStages,
            CodeType = ShaderCodeTypeEXT.SpirvExt,
            CodeSize = (uint)description.Code.Length,
            PCode = description.Code,
            PName = description.EntryPoint
        };
        var handle = CreateShaders([info], [description.Name], [0])[0];
        var shader = new VulkanShader(description.Stage);
        lock (_madeShaders)
        {
            _madeShaders.Add(shader, handle);
        }

        return shader;
    }

    private ShaderEXT HandleOf(IShader shader)
    {
        lock (_madeShaders)
        {
            return _madeShaders.TryGetValue(shader, out var handle)
                ? handle
                : throw new ArgumentException("The shader was not made by this device.", nameof(shader));
        }
    }

    /// <summary>Creates shaders in one call - how linked ones must be made. The binary cache takes only binaries made for
    /// the same <paramref name="layouts"/>, and gives a group either all of its shaders or none.</summary>
    internal ShaderEXT[] CreateShaders(ShaderCreateInfoEXT[] createInfos, string[] names, ulong[] layouts)
    {
        lock (ShaderCreateLock)
        {
            return CreateShadersFromCache(createInfos, names, layouts) ?? CompileShaders(createInfos, names, layouts);
        }
    }

    private ShaderEXT[] CreateShadersFromCache(ShaderCreateInfoEXT[] createInfos, string[] names, ulong[] layouts)
    {
        var binaries = new ShaderCreateInfoEXT[createInfos.Length];
        for (var i = 0; i < createInfos.Length; i++)
        {
            if (!ShaderBinaryCache.TryLoad(this, createInfos[i], names[i], layouts[i], out var binary))
                return null;

            binaries[i] = ShaderBinaryCache.AsBinary(createInfos[i], binary);
        }

        if (LogicalDevice.CreateShadersFromBinary(binaries, out var shaders) == Result.Success)
            return shaders;

        DestroyShaders(shaders);
        return null;
    }

    private ShaderEXT[] CompileShaders(ShaderCreateInfoEXT[] createInfos, string[] names, ulong[] layouts)
    {
        // Creation below can fault natively, which no catch intercepts, so a shader recorded as having taken the process
        // down is refused here. Cache hits and the compile pass stay unguarded.
        var refused = Array.Find(names, name =>
            !ShaderPrecompiler.IsCompilePass && ShaderCompileStats.ForDevice(this).ShouldSkipShader(name));
        if (refused != null)
        {
            // Refusing is not giving up - a child can try it while this process keeps drawing.
            ShaderPrecompiler.TryCompileInBackground(this, refused);

            throw new InvalidOperationException(
                $"Shader '{refused}' is not compiled: building it took the process down before. " +
                "See compile-stats.xml beside the shader cache.");
        }

        // Recorded before creation, so a native fault still leaves the shader's name behind.
        ShaderPrecompiler.NoteShaderInFlight(names[0]);

        var result = LogicalDevice.CreateShaders(createInfos, out var shaders);
        if (result != Result.Success)
        {
            DestroyShaders(shaders);
            ResultHelper.CheckResult(result, nameof(LogicalDevice.CreateShaders));
        }

        for (var i = 0; i < shaders.Length; i++)
        {
            ShaderBinaryCache.Save(this, createInfos[i], names[i], layouts[i], shaders[i]);
        }

        return shaders;
    }

    private void DestroyShaders(ShaderEXT[] shaders)
    {
        foreach (var shader in shaders)
        {
            if (shader != null)
                DestroyShader(shader);
        }
    }

    public void DestroyShader(IShader shader)
    {
        ShaderEXT handle;
        lock (_madeShaders)
        {
            if (!_madeShaders.Remove(shader, out handle))
            {
                throw new ArgumentException("The shader was not made by this device.", nameof(shader));
            }
        }

        DestroyShader(handle);
    }

    internal void DestroyShader(ShaderEXT shaderObject)
    {
        LogicalDevice.DestroyShaderEXT(shaderObject);
    }

    private void CreateCommandPool()
    {
        var graphicsFamily = MainDevice.QueueFamilyContainer.GetFamilyInfo(QueueFlagBits.GraphicsBit);

        var poolInfo = new CommandPoolCreateInfo
        {
            QueueFamilyIndex = graphicsFamily.FamilyIndex,
            Flags = CommandPoolCreateFlagBits.ResetCommandBufferBit
        };
        GraphicsCommandPool = LogicalDevice.CreateCommandPool(poolInfo);

        poolInfo = new CommandPoolCreateInfo
        {
            QueueFamilyIndex = graphicsFamily.FamilyIndex,
            Flags = CommandPoolCreateFlagBits.TransientBit
        };

        TransferCommandPool = LogicalDevice.CreateCommandPool(poolInfo);
        GraphicsQueue = MainDevice.LeaseGraphicsQueue(out _graphicsQueueIndex, out var queueLock);
        GraphicsQueueLock = queueLock;
        _holdsGraphicsQueue = true;
        unsafe
        {
            Log.Logger.Information($"Graphics Queue address of Logical device {new IntPtr(LogicalDevice.NativePointer)}: 0x{new IntPtr(GraphicsQueue.NativePointer).ToString("X2")}");
        }
    }

    private void CreateCommandBuffers()
    {
        var buffersCount = MaxFramesInFlight;
            
        commandBuffers = new CommandBuffer[buffersCount];

        var allocInfo = new CommandBufferAllocateInfo();
        allocInfo.CommandPool = GraphicsCommandPool;
        //allocInfo.Level = IsPrimaryDevice ? CommandBufferLevel.Primary : CommandBufferLevel.Secondary;
        allocInfo.Level = CommandBufferLevel.Primary;
        allocInfo.CommandBufferCount = buffersCount;

        commandBuffers = LogicalDevice.AllocateCommandBuffers(allocInfo);
    }

    private void CreateSyncObjects()
    {
        var semaphoreInfo = new SemaphoreCreateInfo();
            
        var fenceInfo = new FenceCreateInfo();
        fenceInfo.Flags = FenceCreateFlagBits.SignaledBit;

        ImageAvailableSemaphores = LogicalDevice.CreateSemaphores(semaphoreInfo, MaxFramesInFlight);
        //RenderFinishedSemaphores = LogicalDevice.CreateSemaphores(semaphoreInfo, MaxFramesInFlight);
        InFlightFences ??= LogicalDevice.CreateFences(fenceInfo, MaxFramesInFlight);
    }
    
    public Queue GetDeviceQueue(uint queueFamilyIndex, uint queueIndex)
    {
        return LogicalDevice.GetDeviceQueue(queueFamilyIndex, queueIndex);
    }

    public GraphicsResult DeviceWaitIdle()
    {
        return (GraphicsResult)MainDevice.DeviceWaitIdle();
    }

    public bool HasNoFramesInFlight
    {
        get
        {
            if (_recordingFrame)
            {
                return false;
            }

            // Compute of no frame still on the card may read what is retired, as a frame's work may.
            if (_asideTimeline != null && !IsAsideDone(_asideSubmitted))
            {
                return false;
            }

            if (InFlightFences == null)
            {
                return true;
            }

            foreach (var fence in InFlightFences)
            {
                if (LogicalDevice.GetFenceStatus(fence) != Result.Success)
                {
                    return false;
                }
            }

            return true;
        }
    }

    public GraphicsResult WaitForFramesInFlight(ulong timeout)
    {
        if (InFlightFences == null || InFlightFences.Length == 0) return GraphicsResult.Success;

        return (GraphicsResult)MainDevice.Observe(
            LogicalDevice.WaitForFences((uint)InFlightFences.Length, InFlightFences, true, timeout));
    }

    public void TransitionToRenderTarget(IRenderTarget target)
    {
        var commands = CurrentCommandBuffer;
        InsertImageMemoryBarrier(commands, target, AccessFlagBits2.ShaderReadBit, AccessFlagBits2.ColorAttachmentWriteBit,
            ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal,
            PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ColorAttachmentOutputBit,
            PipelineStageFlagBits2.ColorAttachmentOutputBit);
        if (!ReferenceEquals(target.ResolveTexture, target))
        {
            InsertImageMemoryBarrier(commands, target.ResolveTexture, AccessFlagBits2.ShaderReadBit,
                AccessFlagBits2.ColorAttachmentWriteBit, ImageLayout.Undefined, ImageLayout.ColorAttachmentOptimal,
                PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ColorAttachmentOutputBit,
                PipelineStageFlagBits2.ColorAttachmentOutputBit);
        }
    }

    public void TransitionToShaderRead(IRenderTarget target)
    {
        InsertImageMemoryBarrier(CurrentCommandBuffer, target.ResolveTexture, AccessFlagBits2.ColorAttachmentWriteBit,
            AccessFlagBits2.ShaderReadBit, ImageLayout.ColorAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal,
            PipelineStageFlagBits2.ColorAttachmentOutputBit, PipelineStageFlagBits2.FragmentShaderBit);
    }

    public void TransitionToBlend(IRenderTarget target)
    {
        InsertImageMemoryBarrier(CurrentCommandBuffer, target, AccessFlagBits2.ShaderReadBit,
            AccessFlagBits2.ColorAttachmentReadBit | AccessFlagBits2.ColorAttachmentWriteBit,
            ImageLayout.ShaderReadOnlyOptimal, ImageLayout.ColorAttachmentOptimal, PipelineStageFlagBits2.FragmentShaderBit,
            PipelineStageFlagBits2.ColorAttachmentOutputBit);
    }

    public void PreserveDepthBetweenPasses()
    {
        if (CurrentDepthStencilBuffer is not { } depth)
        {
            return;
        }

        const PipelineStageFlagBits2 depthTests =
            PipelineStageFlagBits2.EarlyFragmentTestsBit | PipelineStageFlagBits2.LateFragmentTestsBit;
        InsertImageMemoryBarrier(CurrentCommandBuffer, depth, AccessFlagBits2.DepthStencilAttachmentWriteBit,
            AccessFlagBits2.DepthStencilAttachmentReadBit | AccessFlagBits2.DepthStencilAttachmentWriteBit,
            ImageLayout.DepthStencilAttachmentOptimal, ImageLayout.DepthStencilAttachmentOptimal, depthTests, depthTests);
    }

    // A resolve of depth is done in the color output stage, its writes of the color attachment kind.
    private const PipelineStageFlagBits2 DepthResolving = PipelineStageFlagBits2.EarlyFragmentTestsBit
        | PipelineStageFlagBits2.LateFragmentTestsBit | PipelineStageFlagBits2.ColorAttachmentOutputBit;
    private const AccessFlagBits2 DepthResolveWrites =
        AccessFlagBits2.ColorAttachmentWriteBit | AccessFlagBits2.DepthStencilAttachmentWriteBit;

    public void ResolveDepthInto(IDepthStencilBuffer into)
    {
        RefuseWhileIssuingAside(nameof(ResolveDepthInto));
        if (!EnableDynamicRendering || depthBuffer is not { } depth)
        {
            throw new InvalidOperationException("No depth buffer is drawn into to resolve.");
        }

        ArgumentNullException.ThrowIfNull(into);
        if (into.MSAALevel != MSAALevel.None || into.Width != depth.Width || into.Height != depth.Height
            || into.SurfaceFormat != depth.SurfaceFormat)
        {
            throw new ArgumentException("Depth is resolved into one sample of the depth buffer's format and size.",
                nameof(into));
        }

        if (depth.MSAALevel == MSAALevel.None)
        {
            return;
        }

        depthResolvedFrom = depth;
        depthResolvedInto = into;
        depthResolveBegun = false;
    }

    public void CopyDepthBuffer(IDepthStencilBuffer into)
    {
        RefuseWhileIssuingAside(nameof(CopyDepthBuffer));
        if (!EnableDynamicRendering || depthBuffer is not { } depth)
        {
            throw new InvalidOperationException("No depth buffer is drawn into to copy.");
        }

        if (depth.MSAALevel == MSAALevel.None)
        {
            CopySingleDepthBuffer(depth, into);
            return;
        }

        if (!ReferenceEquals(depthResolvedInto, into) || !ReferenceEquals(depthResolvedFrom, depth) || !depthResolveBegun)
        {
            throw new InvalidOperationException(
                "A depth buffer of many samples is resolved as its rendering ends: ResolveDepthInto before it begins.");
        }

        // Resolved as the rendering suspended for this ended; done resolving, so the drawings reading it write none.
        StopResolvingDepth();
        InsertImageMemoryBarrier(CurrentCommandBuffer, into, DepthResolveWrites, AccessFlagBits2.ShaderReadBit,
            ImageLayout.DepthStencilAttachmentOptimal, ImageLayout.ShaderReadOnlyOptimal, DepthResolving,
            PipelineStageFlagBits2.AllGraphicsBit);
    }

    private void StopResolvingDepth()
    {
        depthResolvedFrom = null;
        depthResolvedInto = null;
        depthResolveBegun = false;
    }

    private void CopySingleDepthBuffer(IDepthStencilBuffer depth, ITexture into)
    {
        const PipelineStageFlagBits2 tests =
            PipelineStageFlagBits2.EarlyFragmentTestsBit | PipelineStageFlagBits2.LateFragmentTestsBit;
        var commands = CurrentCommandBuffer;
        InsertImageMemoryBarrier(commands, depth, AccessFlagBits2.DepthStencilAttachmentWriteBit,
            AccessFlagBits2.TransferReadBit, ImageLayout.DepthStencilAttachmentOptimal, ImageLayout.TransferSrcOptimal,
            tests, PipelineStageFlagBits2.AllTransferBit);
        InsertImageMemoryBarrier(commands, into, AccessFlagBits2.ShaderReadBit, AccessFlagBits2.TransferWriteBit,
            ImageLayout.Undefined, ImageLayout.TransferDstOptimal, PipelineStageFlagBits2.AllGraphicsBit,
            PipelineStageFlagBits2.AllTransferBit);
        var copy = new ImageCopy
        {
            SrcSubresource = new ImageSubresourceLayers { AspectMask = ImageAspectFlagBits.DepthBit, LayerCount = 1 },
            DstSubresource = new ImageSubresourceLayers { AspectMask = ImageAspectFlagBits.DepthBit, LayerCount = 1 },
            SrcOffset = new Offset3D(),
            DstOffset = new Offset3D(),
            Extent = new Extent3D { Width = depth.Width, Height = depth.Height, Depth = 1 }
        };
        commands.CopyImage(depth.GetImage(), ImageLayout.TransferSrcOptimal, into.GetImage(),
            ImageLayout.TransferDstOptimal, 1, copy);
        InsertImageMemoryBarrier(commands, depth, AccessFlagBits2.TransferReadBit,
            AccessFlagBits2.DepthStencilAttachmentReadBit | AccessFlagBits2.DepthStencilAttachmentWriteBit,
            ImageLayout.TransferSrcOptimal, ImageLayout.DepthStencilAttachmentOptimal, PipelineStageFlagBits2.AllTransferBit,
            tests);
        InsertImageMemoryBarrier(commands, into, AccessFlagBits2.TransferWriteBit, AccessFlagBits2.ShaderReadBit,
            ImageLayout.TransferDstOptimal, ImageLayout.ShaderReadOnlyOptimal, PipelineStageFlagBits2.AllTransferBit,
            PipelineStageFlagBits2.AllGraphicsBit);
    }

    public void InsertImageMemoryBarrier(
        CommandBuffer commandBuffer,
        ITexture texture,
        AccessFlagBits2 sourceAccessMask,
        AccessFlagBits2 destinationAccessMask,
        ImageLayout oldLayout,
        ImageLayout newLayout,
        PipelineStageFlagBits2 sourceStageMask,
        PipelineStageFlagBits2 destinationStageMask)
        => InsertImageMemoryBarrier(commandBuffer, texture, sourceAccessMask, destinationAccessMask,
            oldLayout, newLayout, sourceStageMask, destinationStageMask, 0, ~0U);

    /// <summary>The same barrier over one range of mip levels, for building a pyramid. <see cref="ITexture.Layout"/> is
    /// updated only when the range covers the whole image.</summary>
    public void InsertImageMemoryBarrier(
        CommandBuffer commandBuffer,
        ITexture texture,
        AccessFlagBits2 sourceAccessMask,
        AccessFlagBits2 destinationAccessMask,
        ImageLayout oldLayout,
        ImageLayout newLayout,
        PipelineStageFlagBits2 sourceStageMask,
        PipelineStageFlagBits2 destinationStageMask,
        uint baseMipLevel,
        uint levelCount)
    {
        if (texture == null) return;

        RefuseWhileIssuingAside(nameof(InsertImageMemoryBarrier));
        RecordImageMemoryBarrier(commandBuffer, texture, sourceAccessMask, destinationAccessMask, oldLayout, newLayout,
            sourceStageMask, destinationStageMask, baseMipLevel, levelCount);
    }

    private static void RecordImageMemoryBarrier(
        CommandBuffer commandBuffer,
        ITexture texture,
        AccessFlagBits2 sourceAccessMask,
        AccessFlagBits2 destinationAccessMask,
        ImageLayout oldLayout,
        ImageLayout newLayout,
        PipelineStageFlagBits2 sourceStageMask,
        PipelineStageFlagBits2 destinationStageMask,
        uint baseMipLevel,
        uint levelCount,
        uint baseArrayLayer = 0,
        uint layerCount = ~0U)
    {
        var range = new ImageSubresourceRange
        {
            AspectMask = (ImageAspectFlagBits)texture.ImageAspect,
            BaseMipLevel = baseMipLevel,
            LevelCount = levelCount,
            BaseArrayLayer = baseArrayLayer,
            LayerCount = layerCount
        };

        var barrier = new ImageMemoryBarrier2();
        barrier.SrcStageMask = sourceStageMask;
        barrier.DstStageMask = destinationStageMask;
        barrier.SrcQueueFamilyIndex = (~0U);
        barrier.DstQueueFamilyIndex = (~0U);
        barrier.SrcAccessMask = sourceAccessMask;
        barrier.DstAccessMask = destinationAccessMask;
        barrier.OldLayout = oldLayout;
        barrier.NewLayout = newLayout;
        barrier.Image = texture.GetImage();
        barrier.SubresourceRange = range;

        commandBuffer.PipelineBarrier2(new DependencyInfo
        {
            PImageMemoryBarriers = new[] { barrier },
            ImageMemoryBarrierCount = 1
        });

        if (baseMipLevel == 0 && levelCount == ~0U && baseArrayLayer == 0 && layerCount == ~0U)
        {
            texture.Layout = (TextureLayout)newLayout;
        }
    }

    public void TransitionImagesForRendering(CommandBuffer commandBuffer, params ITexture[] inputTargets)
    {
        var barriers = new List<ImageMemoryBarrier2>();
        foreach (var renderTarget in inputTargets)
        {
            var barrier = new ImageMemoryBarrier2();
            barrier.SrcStageMask = PipelineStageFlagBits2.TopOfPipeBit;
            barrier.SrcAccessMask = AccessFlagBits2.None;
            barrier.DstStageMask = PipelineStageFlagBits2.ColorAttachmentOutputBit;
            barrier.DstAccessMask = AccessFlagBits2.ColorAttachmentWriteBit;
            barrier.OldLayout = (ImageLayout)renderTarget.Layout;
            barrier.NewLayout = ImageLayout.ColorAttachmentOptimal;
            barrier.SrcQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED;
            barrier.DstQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED;
            barrier.Image = renderTarget.GetImage();
            barrier.SubresourceRange = new ImageSubresourceRange()
            {
                AspectMask = (ImageAspectFlagBits)renderTarget.ImageAspect,
                BaseMipLevel = 0,
                LevelCount = (~0U),
                BaseArrayLayer = 0,
                LayerCount = (~0U)
            };
            barriers.Add(barrier);

            renderTarget.Layout = TextureLayout.ColorTarget;
        }

        var dependencyInfo = new DependencyInfo();
        dependencyInfo.PImageMemoryBarriers = barriers.ToArray();
        dependencyInfo.ImageMemoryBarrierCount = (uint)barriers.Count;
        
        commandBuffer.PipelineBarrier2(dependencyInfo);
    }
    
    public void TransitionDepthBufferForRendering(CommandBuffer commandBuffer, IDepthStencilBuffer depthBuffer)
    {
        if (depthBuffer == null) return;
        
        var barriers = new List<ImageMemoryBarrier2>();

        var barrier = new ImageMemoryBarrier2();
        barrier.SrcStageMask = PipelineStageFlagBits2.TopOfPipeBit;
        barrier.SrcAccessMask = AccessFlagBits2.None;
        barrier.DstStageMask = PipelineStageFlagBits2.EarlyFragmentTestsBit | PipelineStageFlagBits2.LateFragmentTestsBit;
        barrier.DstAccessMask = AccessFlagBits2.DepthStencilAttachmentWriteBit;
        barrier.OldLayout = ImageLayout.Undefined;
        barrier.NewLayout = ImageLayout.DepthStencilAttachmentOptimal;
        barrier.SrcQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED;
        barrier.DstQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED;
        barrier.Image = depthBuffer.GetImage();
        barrier.SubresourceRange = new ImageSubresourceRange()
        {
            AspectMask =  (ImageAspectFlagBits)this.depthBuffer.ImageAspect,
            BaseMipLevel = 0,
            LevelCount = (~0U),
            BaseArrayLayer = 0,
            LayerCount = (~0U)
        };
        barriers.Add(barrier);

        depthBuffer.Layout = TextureLayout.DepthStencilTarget;

        var dependencyInfo = new DependencyInfo();
        dependencyInfo.PImageMemoryBarriers = barriers.ToArray();
        dependencyInfo.ImageMemoryBarrierCount = (uint)barriers.Count;
        
        commandBuffer.PipelineBarrier2(dependencyInfo);
    }

    /// <summary>
    /// Records a ColorAttachmentOptimal -> PresentSrcKhr barrier for the swapchain image into the given (main)
    /// command buffer, so no separate single-time submit is needed at present time.
    /// </summary>
    private void TransitionPresenterImageForPresent(CommandBuffer commandBuffer, ITexture image)
    {
        if (image == null || image.Layout == TextureLayout.Present) return;

        var barrier = new ImageMemoryBarrier2
        {
            // The swapchain image is filled by a blit, so the source side names the transfer stage too.
            SrcStageMask = PipelineStageFlagBits2.ColorAttachmentOutputBit | PipelineStageFlagBits2.AllTransferBit,
            SrcAccessMask = AccessFlagBits2.ColorAttachmentWriteBit | AccessFlagBits2.TransferWriteBit,
            DstStageMask = PipelineStageFlagBits2.BottomOfPipeBit,
            DstAccessMask = AccessFlagBits2.None,
            OldLayout = (ImageLayout)image.Layout,
            NewLayout = ImageLayout.PresentSrcKhr,
            SrcQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED,
            DstQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED,
            Image = image.GetImage(),
            SubresourceRange = new ImageSubresourceRange
            {
                AspectMask = (ImageAspectFlagBits)image.ImageAspect,
                BaseMipLevel = 0,
                LevelCount = 1,
                BaseArrayLayer = 0,
                LayerCount = 1
            }
        };

        var dependencyInfo = new DependencyInfo
        {
            PImageMemoryBarriers = new[] { barrier },
            ImageMemoryBarrierCount = 1
        };

        commandBuffer.PipelineBarrier2(dependencyInfo);
        image.Layout = TextureLayout.Present;
    }

    public void TransitionImagesAfterRendering(CommandBuffer commandBuffer, params ITexture[] inputTargets)
    {
        var barriers = new List<ImageMemoryBarrier2>();
        foreach (var renderTarget in inputTargets)
        {
            var barrier = new ImageMemoryBarrier2();
            barrier.SrcStageMask = PipelineStageFlagBits2.ColorAttachmentOutputBit;
            barrier.SrcAccessMask = AccessFlagBits2.ColorAttachmentWriteBit;
            barrier.DstStageMask = PipelineStageFlagBits2.FragmentShaderBit;
            barrier.DstAccessMask = AccessFlagBits2.ShaderReadBit;
            barrier.OldLayout = ImageLayout.ColorAttachmentOptimal;
            barrier.NewLayout = ImageLayout.ShaderReadOnlyOptimal;
            barrier.SrcQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED;
            barrier.DstQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED;
            barrier.Image = renderTarget.GetImage();
            barrier.SubresourceRange = new ImageSubresourceRange()
            {
                AspectMask = (ImageAspectFlagBits)renderTarget.ImageAspect,
                BaseMipLevel = 0,
                LevelCount = 1,
                BaseArrayLayer = 0,
                LayerCount = 1
            };
            barriers.Add(barrier);

            renderTarget.Layout = TextureLayout.ShaderRead;
        }
        
        var dependencyInfo = new DependencyInfo();
        dependencyInfo.PImageMemoryBarriers = barriers.ToArray();
        dependencyInfo.ImageMemoryBarrierCount = (uint)barriers.Count;
        
        commandBuffer.PipelineBarrier2(dependencyInfo);
    }
    
    public void TransitionDepthBufferAfterRendering(CommandBuffer commandBuffer, IDepthStencilBuffer depthBuffer)
    {
        if (depthBuffer == null) return;
        
        var barriers = new List<ImageMemoryBarrier2>();

        var barrier = new ImageMemoryBarrier2();
        barrier.SrcStageMask = PipelineStageFlagBits2.EarlyFragmentTestsBit | PipelineStageFlagBits2.LateFragmentTestsBit;
        barrier.SrcAccessMask = AccessFlagBits2.DepthStencilAttachmentWriteBit;
        barrier.DstStageMask = PipelineStageFlagBits2.FragmentShaderBit | PipelineStageFlagBits2.ComputeShaderBit;
        barrier.DstAccessMask = AccessFlagBits2.None;
        barrier.OldLayout = ImageLayout.Undefined;
        barrier.NewLayout = ImageLayout.DepthStencilReadOnlyOptimal;
        barrier.SrcQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED;
        barrier.DstQueueFamilyIndex = Constants.VK_QUEUE_FAMILY_IGNORED;
        barrier.Image = depthBuffer.GetImage();
        barrier.SubresourceRange = new ImageSubresourceRange()
        {
            AspectMask = (ImageAspectFlagBits)this.depthBuffer.ImageAspect,
            BaseMipLevel = 0,
            LevelCount = (~0U),
            BaseArrayLayer = 0,
            LayerCount = (~0U)
        };
        barriers.Add(barrier);

        var dependencyInfo = new DependencyInfo();
        dependencyInfo.PImageMemoryBarriers = barriers.ToArray();
        dependencyInfo.ImageMemoryBarrierCount = (uint)barriers.Count;
        
        commandBuffer.PipelineBarrier2(dependencyInfo);
    }
    
    /// <summary>Why the last <see cref="BeginDraw"/> returned false (a Vulkan device/surface error). Surfaced so a
    /// caller that only sees the bool (e.g. the designer's headless render) can report the real reason, not "render failed".</summary>
    public string LastFrameError { get; private set; }

    // Last fence-wait error already logged. A persistent device error makes BeginDraw fail EVERY frame; logging it per
    // frame floods the Serilog console sink and the render thread then blocks forever on that sink's lock (a slow/stalled
    // console write, held across all loggers) - which turned a recoverable device hiccup into a hard freeze. Log only on a
    // NEW error transition instead.
    private Result _lastFenceWaitError = Result.Success;

    // The factual error code (e.g. ErrorDeviceLost) is only the SYMPTOM; the validation layers carry the real cause.
    // Append whatever they reported so the report isn't a guess. Empty (with a hint) when validation is off.
    private static string DescribeRecentValidation()
    {
        var messages = Adamantium.Graphics.Core.VulkanInstance.RecentValidationMessages;
        if (messages.Count == 0)
            return " (no validation messages captured — run with graphics debug enabled to get the real cause)";
        return "\nValidation layer messages leading up to it:\n  - " + string.Join("\n  - ", messages);
    }

    public bool BeginDraw(float depth = 0f, uint stencil = 0, Action<CommandBuffer> beforeRenderPass = null)
    {
        // A frame broken off before its EndDraw leaves nothing resolving into this one.
        StopResolvingDepth();
        _recordingFrame = true;
        CanPresent = false;
        LastFrameError = null;
        _withheld = false;
        FrameWithheld = false;
        if (MainDevice.IsLost)
        {
            LastFrameError = "the device is lost";
            _recordingFrame = false;
            return false;
        }

        var renderFence = InFlightFences[CurrentFrame];
        var fenceStart = System.Diagnostics.Stopwatch.GetTimestamp();
        var result = MainDevice.Observe(LogicalDevice.WaitForFences(1, renderFence, true, ulong.MaxValue));
        LastFenceWaitMs = System.Diagnostics.Stopwatch.GetElapsedTime(fenceStart).TotalMilliseconds;

        FrameTicket++;
        MainDevice.OnFrameStarted();
        MainDevice.ShaderHotReload.ApplyTo(this);
        ObserveShaderReloads();
        FreeRetiredRecordings();

        if (result != Result.Success && result != Result.Timeout)
        {
            // Only on a NEW error - the per-frame flood on a persistent error froze the render thread on the console sink
            // lock (see _lastFenceWaitError). The expensive fault/validation describe is likewise done once per transition.
            if (result != _lastFenceWaitError)
            {
                _lastFenceWaitError = result;
                LastFrameError = $"WaitForFences returned {result}{MainDevice.DescribeFault()}{DescribeRecentValidation()}";
                Log.Logger.Information($"Wait for fences result: {result}. DETAIL: {LastFrameError}");
            }
            // Nothing was recorded: a frame that never began must not leave the device counted as drawing, or what is
            // retired waits on it for good.
            _recordingFrame = false;
            return false;
        }
        _lastFenceWaitError = Result.Success;   // recovered - re-arm the log for the next new error
        if (Presenter is { IsReady: false })
        {
            _recordingFrame = false;
            return false;
        }

        CurrentBufferPool.Reset();

        // The swapchain image is acquired late, after all fallible recording, so an aborted frame holds no image or semaphore.

        // if (Presenter is SwapChainGraphicsPresenter swapchain)
        // {
        // result = LogicalDevice.AcquireNextImageKHR(swapchain, ulong.MaxValue,
        //     ImageAvailableSemaphores[CurrentFrame], null, ref imageIndex);
        //
        //     if (result == Result.ErrorOutOfDateKhr)
        //     {
        //         return false;
        //     }
        //
        //     if (result != Result.Success && result != Result.SuboptimalKhr)
        //     {
        //         throw new ArgumentException("Failed to acquire swap chain image!");
        //     }
        // }

        var commandBuffer = commandBuffers[CurrentFrame];

        var beginInfo = new CommandBufferBeginInfo();
        beginInfo.Flags = CommandBufferUsageFlagBits.SimultaneousUseBit;
            
        result = commandBuffer.ResetCommandBuffer(0);
            
        if (result != Result.Success)
        {
            throw new Exception("failed to begin recording command buffer!");
        }

        CommandBufferStarted = true;

        // Fresh command buffer => dynamic state is undefined, so the state cache must re-emit everything next draw.
        _stateInitialized = false;
        _vertexBufferCount = 0;
        _depthBiasKnown = false;
        _isTessellationKnown = false;
        _boundShaderPass = null;
        _blendLostByExecute = false;
        _originX = 0;
        _originY = 0;

        //Log.Logger.Information($"Begin Command buffer on {DeviceType} device {DeviceId}");
        result = commandBuffer.BeginCommandBuffer(beginInfo);
        // unsafe
        // {
        //     Log.Logger.Debug($"BeginCommandBuffer was called for {new IntPtr(commandBuffer.NativePointer)}");
        // }
            
        if (result != Result.Success)
        {
            throw new Exception("failed to begin recording command buffer!");
        }

        StartGpuTimer(commandBuffer);
        DescriptorManager.BindTo(this);
        TransitionImagesForRendering(commandBuffer, renderTargets);
        TransitionDepthBufferForRendering(commandBuffer, depthBuffer);

        // Out-of-render-pass work (e.g. shared-surface latch copies) must be recorded here, before BeginRendering,
        // so a later in-pass draw can sample the result the SAME frame (no latency).
        beforeRenderPass?.Invoke(commandBuffer);

        BeginRendering(commandBuffer, false, depth, stencil);

        // LATE acquire (see the note near the top of BeginDraw): every fallible step above - CB begin, image transitions,
        // the beforeRenderPass record, BeginRendering - has run WITHOUT touching the swapchain image, so a failure there
        // aborts the frame with no dangling acquired image. Only now, committed to Submit + Present, do we take one.
        return true;
    }

    /// <summary>Suspends the render pass mid-frame so transfer work, such as a backdrop material reading what is behind it,
    /// goes into the same command buffer. Pair with <see cref="ResumeRendering"/>, which loads the attachment.</summary>
    public void SuspendRendering()
    {
        if (!EnableDynamicRendering) return;

        RefuseWhileIssuingAside(nameof(SuspendRendering));
        CurrentCommandBuffer.EndRendering();
    }

    /// <summary>Re-open the pass suspended by <see cref="SuspendRendering"/>. LoadOp is Load, so the color and depth
    /// already in the target survive - a Clear here would wipe the frame drawn so far.</summary>
    public void ResumeRendering()
    {
        if (!EnableDynamicRendering) return;

        BeginRendering(CurrentCommandBuffer, continueRendering: true);
    }

    public void BeginRendering(CommandBuffer commandBuffer, bool continueRendering = false, float depth = 0f, uint stencil = 0,
        bool keepDepth = false)
    {
        RefuseWhileIssuingAside(nameof(BeginRendering));
        var clearColorValue = new ClearValue
        {
            Color = new ClearColorValue
            {
                Float32 = ClearColor.ToVector4().ToArray()
            }
        };

        var clearDepthValue = new ClearValue
        {
            DepthStencil = new ClearDepthStencilValue
            {
                Depth = depth,
                Stencil = stencil
            }
        };
        
        var loadOperation = continueRendering ? AttachmentLoadOp.Load : AttachmentLoadOp.Clear;

        if (EnableDynamicRendering)
        {
            var colorAttachments = new RenderingAttachmentInfo[renderTargets.Length];
            for (var i = 0; i < renderTargets.Length; i++)
            {
                var renderTarget = renderTargets[i];
                var colorAttachmentInfo = new RenderingAttachmentInfo();
                colorAttachmentInfo.ImageLayout = ImageLayout.ColorAttachmentOptimal;
                colorAttachmentInfo.LoadOp = loadOperation;
                colorAttachmentInfo.StoreOp = AttachmentStoreOp.Store;
                colorAttachmentInfo.ClearValue = clearColorValue;
                if (renderTarget.MSAALevel != MSAALevel.None)
                {
                    colorAttachmentInfo.ImageView = renderTarget.GetImageView();
                    colorAttachmentInfo.ResolveImageView = renderTarget.ResolveTexture.GetImageView();
                    colorAttachmentInfo.ResolveMode = ResolveModeFlagBits.AverageBit;
                    colorAttachmentInfo.ResolveImageLayout = ImageLayout.ColorAttachmentOptimal;
                }
                else
                {
                    colorAttachmentInfo.ImageView = renderTarget.GetImageView();
                }
                colorAttachments[i] = colorAttachmentInfo;
            }

            var width = renderTargets[0].Width;
            var height = renderTargets[0].Height;

            RenderingAttachmentInfo depthAttachmentInfo = null;
            if (depthBuffer != null)
            {
                depthAttachmentInfo = new RenderingAttachmentInfo();
                depthAttachmentInfo.ImageView = depthBuffer.GetImageView();
                depthAttachmentInfo.ImageLayout = ImageLayout.DepthStencilAttachmentOptimal;
                depthAttachmentInfo.ResolveMode = ResolveModeFlagBits.None;
                depthAttachmentInfo.LoadOp = keepDepth ? AttachmentLoadOp.Load : loadOperation;
                depthAttachmentInfo.StoreOp = AttachmentStoreOp.Store;
                depthAttachmentInfo.ClearValue = clearDepthValue;
                if (ReferenceEquals(depthBuffer, depthResolvedFrom))
                {
                    ResolveDepthAsRenderingEnds(commandBuffer, depthAttachmentInfo);
                }
            }

            // InsertImageMemoryBarrier(commandBuffer,
            //     renderTargets[0],
            //     0,
            //     AccessFlagBits.ColorAttachmentWriteBit,
            //     ImageLayout.Undefined,
            //     ImageLayout.ColorAttachmentOptimal,
            //     PipelineStageFlagBits.TopOfPipeBit,
            //     PipelineStageFlagBits.ColorAttachmentOutputBit
            // );
            //
            // InsertImageMemoryBarrier(commandBuffer,
            //     depthBuffer,
            //     0,
            //     AccessFlagBits.DepthStencilAttachmentWriteBit,
            //     ImageLayout.Undefined,
            //     ImageLayout.DepthStencilAttachmentOptimal,
            //     PipelineStageFlagBits.EarlyFragmentTestsBit | PipelineStageFlagBits.LateFragmentTestsBit,
            //     PipelineStageFlagBits.EarlyFragmentTestsBit | PipelineStageFlagBits.LateFragmentTestsBit
            // );

            BeginRendering(commandBuffer, colorAttachments, depthAttachmentInfo, width, height, 1);
        }
    }

    // The depth buffer's first sample written into depthResolvedInto as the rendering beginning ends - a copy cannot take
    // many samples to one, nor a resolve of images depth. Each rendering that ends resolves it anew, after the last.
    private void ResolveDepthAsRenderingEnds(CommandBuffer commandBuffer, RenderingAttachmentInfo depthAttachment)
    {
        var into = depthResolvedInto;
        RecordImageMemoryBarrier(commandBuffer, into, AccessFlagBits2.ShaderReadBit | DepthResolveWrites,
            DepthResolveWrites, (ImageLayout)into.Layout, ImageLayout.DepthStencilAttachmentOptimal,
            PipelineStageFlagBits2.AllGraphicsBit, DepthResolving, 0, ~0U);
        depthAttachment.ResolveMode = ResolveModeFlagBits.SampleZeroBit;
        depthAttachment.ResolveImageView = into.GetImageView();
        depthAttachment.ResolveImageLayout = ImageLayout.DepthStencilAttachmentOptimal;
        depthResolveBegun = true;
    }

    // Opens rendering into the attachments over width by height, into every one of their layers at once. The depth
    // buffer, if any, is attached as the stencil too when it has one: a buffer of depth alone has none to attach.
    private void BeginRendering(CommandBuffer commandBuffer, RenderingAttachmentInfo[] colorAttachments,
        RenderingAttachmentInfo depthAttachment, uint width, uint height, uint layers)
    {
        var renderingInfo = new RenderingInfo();
        if (SupportsRecordedCommands)
        {
            renderingInfo.Flags = RenderingFlagBits.ContentsInlineBitKhr | RenderingFlagBits.ContentsSecondaryCommandBuffersBit;
        }

        renderingInfo.RenderArea = new Rect2D();
        renderingInfo.RenderArea.Extent = new Extent2D(){ Width = width, Height = height};
        renderingInfo.RenderArea.Offset = new Offset2D();
        renderingInfo.PColorAttachments = colorAttachments;
        renderingInfo.ColorAttachmentCount = (uint)colorAttachments.Length;
        if (depthAttachment != null)
        {
            renderingInfo.PDepthAttachment = depthAttachment;
            if (depthBuffer.ImageAspect.HasFlag(TextureAspects.Stencil))
            {
                renderingInfo.PStencilAttachment = depthAttachment;
            }
        }

        renderingInfo.LayerCount = layers;
        commandBuffer.BeginRendering(renderingInfo);
        DescriptorManager.BindTo(this);
    }

    /// <summary>Whether this frame holds a swapchain image. False when the acquire below failed - the caller must then
    /// neither blit nor present, exactly as it must not when Submit never ran.</summary>
    public bool HasSwapchainImage { get; private set; }

    public void WithholdFrame() => _withheld = true;

    public bool FrameWithheld { get; private set; }

    public void EndDraw()
    {
        RefuseWhileIssuingAside(nameof(EndDraw));
        // For the frame alone: a copy never taken - its drawing failed - leaves nothing resolving into the next.
        StopResolvingDepth();

        // Acquired here, after the work: the frame renders offscreen, and acquiring first blocked on the present engine.
        // Everything fallible runs before this, so an aborted frame leaks nothing.
        HasSwapchainImage = false;
        FrameWithheld = _withheld;
        _withheld = false;
        if (Presenter is SwapChainGraphicsPresenter && !FrameWithheld)
        {
            HasSwapchainImage = Presenter.AcquireNextImage(null, ImageAvailableSemaphores[CurrentFrame]);

            if (!HasSwapchainImage)
                LastFrameError = $"swapchain AcquireNextImage failed{DescribeRecentValidation()}";
        }
        else if (Presenter is not SwapChainGraphicsPresenter)
        {
            HasSwapchainImage = Presenter?.AcquireNextImage(null, null) ?? true;   // a render-target presenter owns its image outright
        }

        var commandBuffer = commandBuffers[CurrentFrame];

        if (EnableDynamicRendering)
        {
            commandBuffer.EndRendering();

            //InsertMemoryBarrier();
            // TransitionImagesAfterRendering(commandBuffer, renderTargets);
            // TransitionDepthBufferAfterRendering(commandBuffer, depthBuffer);

            // InsertImageMemoryBarrier(commandBuffer,
            //     renderTargets[0],
            //     AccessFlagBits.ColorAttachmentWriteBit,
            //     0,
            //     ImageLayout.ColorAttachmentOptimal,
            //     ImageLayout.PresentSrcKhr,
            //     PipelineStageFlagBits.ColorAttachmentOutputBit,
            //     PipelineStageFlagBits.BottomOfPipeBit);
        }
        else
        {
            // if (DeviceType == GraphicsDeviceType.Primary)
            // {
            //     commandBuffer.EndRenderPass();
            // }
        }
    }

    public void InsertMemoryBarrier()
    {
        RefuseWhileIssuingAside(nameof(InsertMemoryBarrier));
        var memoryBarrier = new MemoryBarrier2
        {
            SrcStageMask = PipelineStageFlagBits2.ColorAttachmentOutputBit,
            SrcAccessMask = AccessFlagBits2.ColorAttachmentWriteBit,
            DstStageMask = PipelineStageFlagBits2.ColorAttachmentOutputBit,
            DstAccessMask = AccessFlagBits2.ColorAttachmentReadBit
        };

        var dependencyInfo = new DependencyInfo
        {
            MemoryBarrierCount = 1,
            PMemoryBarriers = new[] {memoryBarrier}
        };

        CurrentCommandBuffer.PipelineBarrier2(dependencyInfo);
    }

    public void Submit()
    {
        if (!CommandBufferStarted) return;

        MainDevice.SubmissionLock.Enter();

        //Log.Logger.Debug($"Enter Submit for device {DeviceId}");

        var commandBuffer = CurrentCommandBuffer;
        // No image means the acquire in EndDraw failed (an out-of-date swapchain, i.e. a resize): the frame goes out like a
        // WITHHELD one - its work (stroke expansion, layout transitions, the shared surfaces' copies and semaphores) is
        // submitted, only nothing is shown. Waiting on the ImageAvailable semaphore, which nothing will signal, would hang
        // the device; dropping the frame lost work its semaphore signals stood for. The presenter self-heals on the next
        // frame (OutOfDate rebuild).
        var presents = Presenter is SwapChainGraphicsPresenter && !FrameWithheld && HasSwapchainImage;

        // Transition the swapchain image to PresentSrc inside the MAIN command buffer instead of a separate
        // per-frame single-time submit in Present() (which Present()'s guard then skips).
        if (presents && Presenter is SwapChainGraphicsPresenter presenterForLayout)
        {
            TransitionPresenterImageForPresent(commandBuffer, presenterForLayout.GetCurrentImage());
        }

        StopGpuTimer(commandBuffer);
        var result = commandBuffer.EndCommandBuffer();
        // unsafe
        // {
        //     Log.Logger.Debug($"EndCommandBuffer was called for {new IntPtr(commandBuffer.NativePointer)}");
        // }

        if (result != Result.Success)
        {
            throw new Exception("failed to record command buffer!");
        }

        CommandBufferStarted = false;
            
        var waits = new System.Collections.Generic.List<SemaphoreSubmitInfo>();
        var signals = new System.Collections.Generic.List<SemaphoreSubmitInfo>();

        if (presents && Presenter is SwapChainGraphicsPresenter swapChainGraphicsPresenter)
        {
            waits.Add(new SemaphoreSubmitInfo
            {
                Semaphore = ImageAvailableSemaphores[CurrentFrame],
                // The acquired image is first transitioned and blitted, both transfer work, so the wait covers the transfer stage.
                StageMask = (ulong)(PipelineStageFlagBits2.ColorAttachmentOutputBit | PipelineStageFlagBits2.AllTransferBit)
            });
            signals.Add(new SemaphoreSubmitInfo
            {
                Semaphore = swapChainGraphicsPresenter.CurrentRenderFinishedSemaphore,
                StageMask = (ulong)PipelineStageFlagBits2.AllCommandsBit
            });
        }

        for (int i = 0; i < _extraWaitSemaphores.Count; i++)
        {
            waits.Add(new SemaphoreSubmitInfo
            {
                Semaphore = _extraWaitSemaphores[i],
                Value = _extraWaitValues[i],
                StageMask = (ulong)_extraWaitStages[i]
            });
        }
        for (int i = 0; i < _extraSignalSemaphores.Count; i++)
        {
            signals.Add(new SemaphoreSubmitInfo
            {
                Semaphore = _extraSignalSemaphores[i],
                Value = _extraSignalValues[i],
                StageMask = (ulong)PipelineStageFlagBits2.AllCommandsBit
            });
        }
        _extraWaitSemaphores.Clear(); _extraWaitStages.Clear(); _extraWaitValues.Clear();
        _extraSignalSemaphores.Clear(); _extraSignalValues.Clear();

        var submitInfo = new SubmitInfo2
        {
            WaitSemaphoreInfoCount = (uint)waits.Count,
            PWaitSemaphoreInfos = waits.ToArray(),
            CommandBufferInfoCount = 1,
            PCommandBufferInfos = new[] { new CommandBufferSubmitInfo { CommandBuffer = CurrentCommandBuffer } },
            SignalSemaphoreInfoCount = (uint)signals.Count,
            PSignalSemaphoreInfos = signals.ToArray()
        };

        var renderFence = InFlightFences[CurrentFrame];
            
        result = LogicalDevice.ResetFences(1, renderFence);

        if (result != Result.Success)
        {
            Log.Logger.Error($"failed to reset fences. Result: {result}");
            //throw new Exception($"failed to reset fences. Result: {result}");
        }

        lock (GraphicsQueueLock)
        {
            result = GraphicsQueue.QueueSubmit2(1, submitInfo, renderFence);
        }

        _recordingFrame = false;

        if (result != Result.Success)
        {
            Log.Logger.Error($"failed to submit draw command buffer! Result was {result}");
        }

        CanPresent = !FrameWithheld && HasSwapchainImage;

        MainDevice.SubmissionLock.Exit();
        MainDevice.Observe(result);
    }

    public void FrameEnded()
    {
        UpdateCurrentFrameNumber();
    }

    private void UpdateCurrentFrameNumber()
    {
        frame = (CurrentFrame + 1) % MaxFramesInFlight;
    }

    public void SetObjectDebugName(ulong objectHandle, ObjectType objectType, string name)
    {
        if (string.IsNullOrEmpty(name) || !VulkanInstance.IsExtensionEnabled(Constants.VK_EXT_DEBUG_UTILS_EXTENSION_NAME))
        {
            return;
        }

        var nameInfo = new DebugUtilsObjectNameInfoEXT
        {
            ObjectType = objectType,
            ObjectHandle = objectHandle,
            PObjectName = name
        };
        using var ctx = new NativeContext(nameInfo.GetSize(), stackalloc byte[(int)MarshalingUtils.StackAllocThreshold]);
        var infoPtr = nameInfo.MarshalToNative(ctx);
        var result = LogicalDevice.SetDebugUtilsObjectNameEXT(infoPtr);
        ResultHelper.CheckResult(result, nameof(SetObjectDebugName));
    }

    // A SPAN, not `params Viewport[]`. The generated binding underneath already takes a ReadOnlySpan - the whole binding
    // layer is written for zero allocation - and taking an array here allocated a one-element one at every call site,
    // undoing that at the last step. The tracking collections went with it: nothing reads them (Viewports/Scissors below
    // answer from the arrays), so re-filling one per call was work done for nobody on the hottest path in the renderer.
    public void SetViewports(params ReadOnlySpan<Viewport<float>> viewports)
    {
        if (viewports.IsEmpty) return;

        // Unchanged means nothing to say: this used to marshal the viewport to the command buffer on every call, and the
        // draw that follows sends it AGAIN through SetDrawingState.
        if (viewports.Length == 1 && viewportsArray.Length == 1 && viewports[0] == viewportsArray[0]) return;

        // Kept in an array WE own, refilled in place: a span cannot be stored, and re-allocating one per change would put
        // back the allocation this exists to remove. See CurrentViewports - it is a live view, not a snapshot.
        if (viewportsArray.Length != viewports.Length) viewportsArray = new Viewport<float>[viewports.Length];
        viewports.CopyTo(viewportsArray);

        if (_hashing)
        {
            Hash(0x5E7F);
            HashViewportsAndScissors(viewportsArray, default);
        }
    }

    public void SetScissors(params ReadOnlySpan<Rectangle<int>> scissors)
    {
        if (scissors.IsEmpty) return;

        // Same as SetViewports: a run of draws under one clip asked for the same rect over and over. Measured at 166
        // bytes a call before the span, and a replayed batch segment makes TWO of them - its own clip, then the full one
        // back - which was 53% of everything a replayed segment allocated.
        if (scissors.Length == 1 && scissorsArray.Length == 1 && scissors[0] == scissorsArray[0]) return;

        if (scissorsArray.Length != scissors.Length) scissorsArray = new Rectangle<int>[scissors.Length];
        scissors.CopyTo(scissorsArray);

        if (_hashing)
        {
            Hash(0x5C15);
            HashViewportsAndScissors(default, scissorsArray);
        }
    }

    // The most recently set viewport/scissor, so code that interrupts the pass to render to another target (the font
    // renderer's offscreen text target) can save and restore the exact clip that was active rather than resetting it
    // to the full attachment (which left the resumed pass drawing unclipped).
    public ReadOnlySpan<Rectangle<int>> CurrentScissors => scissorsArray;
    public ReadOnlySpan<Viewport<float>> CurrentViewports => viewportsArray;

    /// <summary>Where the top-left corner of the target being drawn into lies in the coordinates viewports and scissors
    /// are given in. Zero for a target that is the whole surface; a target that holds one region of it (a layer) sets the
    /// region's corner, and everything keeps drawing in the surface's coordinates. <see cref="CurrentViewports"/> and
    /// <see cref="CurrentScissors"/> stay in those coordinates; only what reaches the GPU is moved. A shader that compares
    /// its fragment position with surface coordinates adds this to the fragment.</summary>
    public NativePoint TargetOrigin
    {
        get => new(_originX, _originY);
        set
        {
            if (value.X == _originX && value.Y == _originY)
            {
                return;
            }

            _originX = value.X;
            _originY = value.Y;
            _cViewportCount = 0;
            _cScissorCount = 0;
        }
    }

    private ReadOnlySpan<Viewport> InTarget(Viewport<float>[] viewports)
    {
        if (_sentViewports.Length != viewports.Length)
        {
            _sentViewports = new Viewport[viewports.Length];
        }

        for (var i = 0; i < viewports.Length; i++)
        {
            var sent = _sentViewports[i] ??= new Viewport();
            var viewport = viewports[i];
            sent.X = viewport.X - _originX;
            sent.Y = viewport.Y - _originY;
            sent.Width = viewport.Width;
            sent.Height = viewport.Height;
            sent.MinDepth = viewport.MinDepth;
            sent.MaxDepth = viewport.MaxDepth;
        }

        return _sentViewports;
    }

    private ReadOnlySpan<Rect2D> InTarget(Rectangle<int>[] scissors)
    {
        if (_sentScissors.Length != scissors.Length)
        {
            _sentScissors = new Rect2D[scissors.Length];
        }

        for (var i = 0; i < scissors.Length; i++)
        {
            long x = (long)scissors[i].X - _originX;
            long y = (long)scissors[i].Y - _originY;
            long width = scissors[i].Width;
            long height = scissors[i].Height;
            if (x < 0)
            {
                width += x;
                x = 0;
            }

            if (y < 0)
            {
                height += y;
                y = 0;
            }

            var sent = _sentScissors[i] ??= new Rect2D { Offset = new Offset2D(), Extent = new Extent2D() };
            sent.Offset.X = (int)x;
            sent.Offset.Y = (int)y;
            sent.Extent.Width = (uint)Math.Max(0, width);
            sent.Extent.Height = (uint)Math.Max(0, height);
        }

        return _sentScissors;
    }

    public void SetRenderTargets(params IRenderTarget[] renderTargets)
    {
        this.renderTargets = renderTargets;
        if (renderTargets.Length > 0)
        {
            CurrentRenderTarget = renderTargets[0];
        }
        else
        {
            CurrentRenderTarget = null;
        }
    }

    public void SetDepthBuffer(IDepthStencilBuffer depthBuffer)
    {
        this.depthBuffer = depthBuffer;
        if (depthBuffer != null)
        {
            CurrentDepthStencilBuffer = depthBuffer;
        }
    }

    public Type VertexType
    {
        get => _vertexLayout == null ? null : _vertexLayout.Types[0];
        set
        {
            if (value == null)
                SetVertexTypes();
            else
                SetVertexTypes(value);
        }
    }

    public ReadOnlySpan<Type> VertexTypes => _vertexLayout == null ? default : _vertexLayout.Types;

    public void SetVertexTypes(params ReadOnlySpan<Type> vertexTypes)
    {
        if (VertexTypes.SequenceEqual(vertexTypes)) return;

        _vertexLayout = vertexTypes.IsEmpty ? null : LayoutOf(vertexTypes);
        RaisePropertyChanged(nameof(VertexType));
    }

    private VertexLayout LayoutOf(ReadOnlySpan<Type> vertexTypes)
    {
        foreach (var known in _vertexLayouts)
        {
            if (known.Types.SequenceEqual(vertexTypes))
                return known;
        }

        var layout = new VertexLayout(vertexTypes);
        _vertexLayouts.Add(layout);
        return layout;
    }

    public void SetVertexBuffer(IBuffer vertexBuffer)
    {
        if (_hashing)
        {
            Hash(0xB0F1);
            HashBuffer(vertexBuffer);
            if (_swallowing) return;
        }

        BindVertexBuffer(CurrentCommandBuffer, vertexBuffer);
    }

    public void SetVertexBuffers(params ReadOnlySpan<IBuffer> vertexBuffers)
    {
        if (vertexBuffers.IsEmpty) return;

        if (_hashing)
        {
            Hash(0xB0F2);
            foreach (var buffer in vertexBuffers) HashBuffer(buffer);
            if (_swallowing) return;
        }

        if (_vertexBuffers.Length < vertexBuffers.Length)
            Array.Resize(ref _vertexBuffers, vertexBuffers.Length);
        for (var i = 0; i < vertexBuffers.Length; i++)
            _vertexBuffers[i] = vertexBuffers[i].GetBuffer();
        _vertexBufferCount = vertexBuffers.Length;
        BindVertexBuffers(CurrentCommandBuffer);
    }

    private void BindVertexBuffer(CommandBuffer commandBuffer, IBuffer vertexBuffer)
    {
        _vertexBuffers[0] = vertexBuffer.GetBuffer();
        _vertexBufferCount = 1;
        BindVertexBuffers(commandBuffer);
    }

    private void BindVertexBuffers(CommandBuffer commandBuffer)
    {
        _vertexBuffersLayout = _vertexLayout;

        Span<VkDeviceSize> offsets = stackalloc VkDeviceSize[_vertexBufferCount];
        Span<VkDeviceSize> strides = stackalloc VkDeviceSize[_vertexBufferCount];
        offsets.Clear();
        strides.Clear();
        var bindings = _vertexLayout?.Bindings ?? [];
        for (var i = 0; i < Math.Min(bindings.Length, strides.Length); i++)
            strides[i] = bindings[i].Stride;

        commandBuffer.BindVertexBuffers2(0, (uint)_vertexBufferCount, _vertexBuffers.AsSpan(0, _vertexBufferCount), offsets,
            ReadOnlySpan<VkDeviceSize>.Empty, strides);
    }

    public void SetIndexBuffer(IBuffer indexBuffer)
    {
        if (_hashing)
        {
            Hash(0xB0F3);
            HashBuffer(indexBuffer);
            if (_swallowing) return;
        }

        CurrentCommandBuffer.BindIndexBuffer(indexBuffer.GetBuffer(), 0, IndexType.Uint32);
    }

    private unsafe void HashBuffer(IBuffer buffer) => HashHandle(buffer.GetBuffer().NativePointer);

    private void SetDrawingState(CommandBuffer commandBuffer)
    {
        // Viewport/scissor: only when they actually differ from what this command buffer was last told. They vary per clip
        // region, but a run of draws under ONE clip - which is what a batch segment is - re-sent the same rect every time.
        if (!_stateInitialized || viewportsArray.Length != _cViewportCount || (viewportsArray.Length == 1 && viewportsArray[0] != _cViewport) || viewportsArray.Length > 1)
        {
            commandBuffer.SetViewportWithCount((uint)viewportsArray.Length, InTarget(viewportsArray));
            _cViewportCount = (uint)viewportsArray.Length;
            if (viewportsArray.Length == 1) _cViewport = viewportsArray[0];
        }

        if (!_stateInitialized || scissorsArray.Length != _cScissorCount || (scissorsArray.Length == 1 && scissorsArray[0] != _cScissor) || scissorsArray.Length > 1)
        {
            commandBuffer.SetScissorWithCount((uint)scissorsArray.Length, InTarget(scissorsArray));
            _cScissorCount = (uint)scissorsArray.Length;
            if (scissorsArray.Length == 1) _cScissor = scissorsArray[0];
        }

        // Emit each remaining dynamic state only when it changed since the previous draw. The cache is
        // invalidated at BeginDraw, so the first draw of a command buffer still emits everything.
        if (!_stateInitialized || _cVertexLayout != _vertexLayout)
        {
            if (_vertexLayout == null)
            {
                // No vertex input: a draw whose vertices come only from SV_VertexID and whose per-instance data is read
                // from a storage buffer by SV_InstanceID (the instanced SDF batch). Bind an EMPTY vertex-input state so
                // the pipeline expects no vertex buffer.
                commandBuffer.SetVertexInputEXT(0, default(VertexInputBindingDescription2EXT), 0, System.Array.Empty<VertexInputAttributeDescription2EXT>());
            }
            else
            {
                commandBuffer.SetVertexInputEXT((uint)_vertexLayout.Bindings.Length, _vertexLayout.Bindings,
                    (uint)_vertexLayout.Inputs.Length, _vertexLayout.Inputs);
            }
            _cVertexLayout = _vertexLayout;
        }
        if (_vertexBufferCount > 0 && _vertexBuffersLayout != _vertexLayout)
            BindVertexBuffers(commandBuffer);
        if (!_stateInitialized || _cRasterizerDiscard != RasterizerDiscardEnabled)
        { commandBuffer.SetRasterizerDiscardEnable(RasterizerDiscardEnabled); _cRasterizerDiscard = RasterizerDiscardEnabled; }
        if (!_stateInitialized || _cTopology != PrimitiveTopology)
        { commandBuffer.SetPrimitiveTopology((VkPrimitiveTopology)PrimitiveTopology); _cTopology = PrimitiveTopology; }
        if (!_isMeshShaderBound && (_isTessellating || PrimitiveTopology == PrimitiveType.PatchList))
        {
            SetTessellationState(commandBuffer);
        }
        var primitiveRestart = PrimitiveRestartEnable && IsStripTopology(PrimitiveTopology);
        if (!_stateInitialized || _cPrimitiveRestart != primitiveRestart)
        { commandBuffer.SetPrimitiveRestartEnable(primitiveRestart); _cPrimitiveRestart = primitiveRestart; }
        if (!_stateInitialized || _cMsaa != MSAALevel)
        {
            commandBuffer.SetRasterizationSamplesEXT((SampleCountFlagBits)MSAALevel);
            commandBuffer.SetSampleMaskEXT((SampleCountFlagBits)MSAALevel, VulkanSampleMask());
            _cMsaa = MSAALevel;
        }
        if (!_stateInitialized || _cAlphaToCoverage != AlphaToCoverageEnable)
        { commandBuffer.SetAlphaToCoverageEnableEXT(AlphaToCoverageEnable); _cAlphaToCoverage = AlphaToCoverageEnable; }
        var polygonMode = MainDevice.IsFillModeNonSolidEnabled ? PolygonMode : FillMode.Solid;
        if (!_stateInitialized || _cPolygonMode != polygonMode)
        { commandBuffer.SetPolygonModeEXT((PolygonMode)polygonMode); _cPolygonMode = polygonMode; }
        if (!_stateInitialized || _cLineWidth != LineWidth)
        { commandBuffer.SetLineWidth(LineWidth); _cLineWidth = LineWidth; }

        if (!_stateInitialized || _cCullMode != CullMode)
        { commandBuffer.SetCullMode((CullModeFlagBits)CullMode); _cCullMode = CullMode; }
        if (!_stateInitialized || _cFrontFace != FrontFace)
        { commandBuffer.SetFrontFace((FrontFace)FrontFace); _cFrontFace = FrontFace; }
        if (!_stateInitialized || _cDepthWrite != DepthWriteEnable)
        { commandBuffer.SetDepthWriteEnable(DepthWriteEnable); _cDepthWrite = DepthWriteEnable; }
        if (!_stateInitialized || _cDepthTest != DepthTestEnabled)
        { commandBuffer.SetDepthTestEnable(DepthTestEnabled); _cDepthTest = DepthTestEnabled; }
        if (!_stateInitialized || _cDepthCompare != DepthCompareFunction)
        { commandBuffer.SetDepthCompareOp((CompareOp)DepthCompareFunction); _cDepthCompare = DepthCompareFunction; }
        if (!_stateInitialized || _cDepthBounds != DepthBoundsTestEnabled)
        { commandBuffer.SetDepthBoundsTestEnable(DepthBoundsTestEnabled); _cDepthBounds = DepthBoundsTestEnabled; }
        if (!_stateInitialized || _cDepthBias != DepthBiasEnabled)
        { commandBuffer.SetDepthBiasEnable(DepthBiasEnabled); _cDepthBias = DepthBiasEnabled; }
        var biasClamp = MainDevice.IsDepthBiasClampEnabled ? DepthBiasClamp : 0;
        if (DepthBiasEnabled && (!_depthBiasKnown || _cDepthBiasConstant != DepthBiasConstantFactor
                                                  || _cDepthBiasSlope != DepthBiasSlopeFactor
                                                  || _cDepthBiasClamp != biasClamp))
        {
            commandBuffer.SetDepthBias(DepthBiasConstantFactor, biasClamp, DepthBiasSlopeFactor);
            _cDepthBiasConstant = DepthBiasConstantFactor;
            _cDepthBiasSlope = DepthBiasSlopeFactor;
            _cDepthBiasClamp = biasClamp;
            _depthBiasKnown = true;
        }
        if (!_stateInitialized || _cDepthClamp != DepthClampEnable)
        { commandBuffer.SetDepthClampEnableEXT(DepthClampEnable); _cDepthClamp = DepthClampEnable; }
        if (!_stateInitialized || _cStencilTest != StencilTestEnabled)
        { commandBuffer.SetStencilTestEnable(StencilTestEnabled); _cStencilTest = StencilTestEnabled; }
        if (StencilTestEnabled)
        {
            commandBuffer.SetStencilOp(BothStencilFaces, StencilOp.Keep, (StencilOp)StencilPassOp, StencilOp.Keep,
                (CompareOp)StencilCompareOp);
            commandBuffer.SetStencilCompareMask(BothStencilFaces, 0xFF);
            commandBuffer.SetStencilWriteMask(BothStencilFaces, StencilWriteMask);
            commandBuffer.SetStencilReference(BothStencilFaces, StencilReference);
        }
        if (!_stateInitialized || _cLogicOp != LogicOperationsEnabled)
        { commandBuffer.SetLogicOpEnableEXT(LogicOperationsEnabled); _cLogicOp = LogicOperationsEnabled; }

        // Color-blend state DOES vary between UI draws (text uses premultiplied), which is why it used to be sent every
        // time - but comparing six enum fields is nothing against three marshaled calls, and a run of same-material draws
        // sends none of them.
        var targets = Math.Max(1, renderTargets?.Length ?? 0);
        if (targets > 1 || TargetBlendEquations != null)
        {
            SendTargetsBlend(commandBuffer, targets);
        }
        else
        {
            if (!_stateInitialized || !_cBlendKnown || _cBlendEq != ColorBlendEquation)
            {
                commandBuffer.SetColorBlendEquationEXT(0, 1, Write(ColorBlendEquation, _blendEquation));
                _cBlendEq = ColorBlendEquation;
            }
            if (!_stateInitialized || !_cBlendKnown || _cBlendEnable != (bool)ColorBlendEnabled)
            { commandBuffer.SetColorBlendEnableEXT(0, 1, ColorBlendEnabled); _cBlendEnable = ColorBlendEnabled; }
            if (!_stateInitialized || !_cBlendKnown || _cWriteMask != ColorComponentFlags)
            {
                commandBuffer.SetColorWriteMaskEXT(0, 1, (ColorComponentFlagBits)ColorComponentFlags);
                _cWriteMask = ColorComponentFlags;
            }
            _cBlendKnown = true;
        }

        if (_blendLostByExecute && _recording == null)
        {
            DrawUnblendedOnce(commandBuffer, targets);
        }

        _stateInitialized = true;
    }

    // WORKAROUND, remove once AMD fixes it: on an RX 5700 XT (driver 26.11.2) a blended draw after vkCmdExecuteCommands draws
    // nothing until a draw without blending has run, and setting the blend again does not help. A draw of no vertices does.
    private void DrawUnblendedOnce(CommandBuffer commandBuffer, int targets)
    {
        _blendLostByExecute = false;
        var off = new Adamantium.Vulkan.Core.Interop.VkBool32[targets];
        commandBuffer.SetColorBlendEnableEXT(0, (uint)targets, off);
        if (_isMeshShaderBound)
        {
            commandBuffer.DrawMeshTasksEXT(0, 1, 1);
        }
        else
        {
            commandBuffer.Draw(0, 1, 0, 0);
        }

        if (targets > 1 || TargetBlendEquations != null)
        {
            SendTargetsBlend(commandBuffer, targets);
        }
        else
        {
            commandBuffer.SetColorBlendEnableEXT(0, 1, ColorBlendEnabled);
        }
    }

    // Every target of the pass gets its blend - a target left without one blends undefined. Sent whole each draw, so the
    // single-target state is sent afresh after.
    private void SendTargetsBlend(CommandBuffer commandBuffer, int targets)
    {
        if (_targetEquations.Length < targets)
        {
            _targetEquations = new ColorBlendEquationEXT[targets];
            _targetEnables = new Adamantium.Vulkan.Core.Interop.VkBool32[targets];
            _targetMasks = new ColorComponentFlagBits[targets];
        }

        var equations = TargetBlendEquations;
        for (var i = 0; i < targets; i++)
        {
            var equation = equations != null && i < equations.Length ? equations[i] : ColorBlendEquation;
            _targetEquations[i] = Write(equation, _targetEquations[i] ?? new ColorBlendEquationEXT());
            _targetEnables[i] = ColorBlendEnabled;
            _targetMasks[i] = (ColorComponentFlagBits)ColorComponentFlags;
        }

        commandBuffer.SetColorBlendEquationEXT(0, (uint)targets, _targetEquations);
        commandBuffer.SetColorBlendEnableEXT(0, (uint)targets, _targetEnables);
        commandBuffer.SetColorWriteMaskEXT(0, (uint)targets, _targetMasks);
        _cBlendKnown = false;
    }

    private void SetTessellationState(CommandBuffer commandBuffer)
    {
        var maxPatchSize = Adapter.AdapterProperties.Limits.MaxTessellationPatchSize;
        if (!_isTessellating)
        {
            throw new InvalidOperationException($"{CurrentEffectPass?.Name} does not tessellate, so it draws no " +
                                                $"{nameof(PrimitiveType.PatchList)}.");
        }

        if (PrimitiveTopology != PrimitiveType.PatchList)
        {
            throw new InvalidOperationException($"{CurrentEffectPass?.Name} tessellates, so it draws a " +
                                                $"{nameof(PrimitiveType.PatchList)}, not a {PrimitiveTopology}.");
        }

        if (PatchControlPoints < 1 || PatchControlPoints > maxPatchSize)
        {
            throw new InvalidOperationException($"{CurrentEffectPass?.Name} tessellates patches of " +
                                                $"{nameof(PatchControlPoints)} points, from 1 to {maxPatchSize} on " +
                                                $"this device, and it is {PatchControlPoints}.");
        }

        if (_inputPatchSize != 0 && PatchControlPoints != _inputPatchSize)
        {
            throw new InvalidOperationException($"{CurrentEffectPass?.Name} reads patches of {_inputPatchSize} " +
                                                $"control points, and {nameof(PatchControlPoints)} is " +
                                                $"{PatchControlPoints}.");
        }

        if (!_isTessellationKnown || _cPatchControlPoints != PatchControlPoints)
        { commandBuffer.SetPatchControlPointsEXT(PatchControlPoints); _cPatchControlPoints = PatchControlPoints; }
        if (!_isTessellationKnown || _cDomainOrigin != TessellationDomainOrigin)
        {
            commandBuffer.SetTessellationDomainOriginEXT((TessellationDomainOrigin)TessellationDomainOrigin);
            _cDomainOrigin = TessellationDomainOrigin;
        }
        _isTessellationKnown = true;
    }

    public void Draw(ulong vertexCount, uint instanceCount, uint firstVertex = 0, uint firstInstance = 0)
    {
        if (CurrentEffectPass == null)
        {
            throw new ArgumentNullException("Effect pass should be applied before executing draw");
        }

        CheckDrawKind(isMeshTaskDraw: false);
        if (_hashing)
        {
            HashDrawState();
            Hash(0xD1);
            Hash(vertexCount);
            Hash(((ulong)instanceCount << 32) | firstVertex);
            Hash(firstInstance);
            if (_swallowing)
            {
                _stateInitialized = true;
                return;
            }
        }

        var commandBuffer = CurrentCommandBuffer;
        SetDrawingState(commandBuffer);

        commandBuffer.Draw((uint)vertexCount, instanceCount, firstVertex, firstInstance);
    }

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0, int vertexOffset = 0,
        uint firstInstance = 0)
    {
        CheckDrawKind(isMeshTaskDraw: false);
        if (_hashing)
        {
            HashDrawState();
            Hash(0xD7);
            Hash(((ulong)indexCount << 32) | instanceCount);
            Hash(((ulong)firstIndex << 32) | (uint)vertexOffset);
            Hash(firstInstance);
            if (_swallowing)
            {
                _stateInitialized = true;
                return;
            }
        }

        var commandBuffer = CurrentCommandBuffer;
        SetDrawingState(commandBuffer);

        commandBuffer.DrawIndexed(indexCount, instanceCount, firstIndex, vertexOffset, firstInstance);
    }

    public void DrawMeshTasks(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1)
    {
        if (CurrentEffectPass == null)
        {
            throw new ArgumentNullException("Effect pass should be applied before executing draw");
        }

        CheckDrawKind(isMeshTaskDraw: true);
        CheckMeshTaskCount(groupCountX, groupCountY, groupCountZ);
        if (_hashing)
        {
            HashDrawState();
            Hash(0xD5);
            Hash(((ulong)groupCountX << 32) | groupCountY);
            Hash(groupCountZ);
            if (_swallowing)
            {
                _stateInitialized = true;
                return;
            }
        }

        var commandBuffer = CurrentCommandBuffer;
        SetDrawingState(commandBuffer);

        commandBuffer.DrawMeshTasksEXT(groupCountX, groupCountY, groupCountZ);
    }

    private void CheckDrawKind(bool isMeshTaskDraw)
    {
        if (_isMeshShaderBound && !isMeshTaskDraw)
        {
            throw new InvalidOperationException($"{CurrentEffectPass?.Name} is a mesh pass, drawn by " +
                                                $"{nameof(DrawMeshTasks)}, not by vertices.");
        }

        if (!_isMeshShaderBound && isMeshTaskDraw)
        {
            throw new InvalidOperationException($"{CurrentEffectPass?.Name} has no mesh shader to launch tasks of; " +
                                                "it is drawn by vertices.");
        }
    }

    private void CheckMeshTaskCount(uint groupCountX, uint groupCountY, uint groupCountZ)
    {
        var limits = Adapter.MeshShaderProperties;
        if (limits == null)
        {
            throw new NotSupportedException($"{Adapter.AdapterProperties.DeviceName} has no VK_EXT_mesh_shader to " +
                                            "draw mesh tasks with.");
        }

        var (stage, maxCounts, maxTotal) = _isTaskShaderBound
            ? ("task", limits.MaxTaskWorkGroupCount, limits.MaxTaskWorkGroupTotalCount)
            : ("mesh", limits.MaxMeshWorkGroupCount, limits.MaxMeshWorkGroupTotalCount);
        var maxCount = maxCounts.Span;
        var total = (ulong)groupCountX * groupCountY * groupCountZ;
        if (groupCountX > maxCount[0] || groupCountY > maxCount[1] || groupCountZ > maxCount[2] || total > maxTotal)
        {
            throw new ArgumentOutOfRangeException(nameof(groupCountX),
                $"{groupCountX}x{groupCountY}x{groupCountZ} {stage} workgroups are more than this device launches: " +
                $"at most {maxCount[0]}x{maxCount[1]}x{maxCount[2]}, {maxTotal} in all.");
        }
    }

    // indexCount lets the caller draw fewer indices than the buffer holds - needed for an over-allocated/reused index
    // buffer (its capacity exceeds the live geometry). 0 means "the whole buffer" (its ElementCount), as before.
    public void DrawIndexed(IBuffer vertexBuffer, IBuffer indexBuffer, uint instanceCount = 1, uint indexCount = 0)
    {
        CheckDrawKind(isMeshTaskDraw: false);
        if (_hashing)
        {
            HashDrawState();
            Hash(0xD2);
            HashBuffer(vertexBuffer);
            HashBuffer(indexBuffer);
            Hash(((ulong)instanceCount << 32) | (indexCount > 0 ? indexCount : (uint)indexBuffer.ElementCount));
            if (_swallowing)
            {
                _stateInitialized = true;
                return;
            }
        }

        var commandBuffer = CurrentCommandBuffer;

        SetDrawingState(commandBuffer);

        BindVertexBuffer(commandBuffer, vertexBuffer);

        commandBuffer.BindIndexBuffer(indexBuffer.GetBuffer(), 0, IndexType.Uint32);

        commandBuffer.DrawIndexed(indexCount > 0 ? indexCount : (uint)indexBuffer.ElementCount, instanceCount, 0, 0, 0);
    }

    // Non-indexed instanced draw: binds the vertex buffer and draws vertexCount vertices as instanceCount instances. For
    // a mesh that is an explicit triangle list with no index buffer (how UI shape fills tessellate) - the non-indexed
    // twin of DrawIndexed; instancing (instanceCount) works identically, indices are not required.
    public void Draw(IBuffer vertexBuffer, uint vertexCount, uint instanceCount = 1)
    {
        if (CurrentEffectPass == null)
        {
            throw new ArgumentNullException("Effect pass should be applied before executing draw");
        }

        CheckDrawKind(isMeshTaskDraw: false);
        if (_hashing)
        {
            HashDrawState();
            Hash(0xD3);
            HashBuffer(vertexBuffer);
            Hash(((ulong)instanceCount << 32) | vertexCount);
            if (_swallowing)
            {
                _stateInitialized = true;
                return;
            }
        }

        var commandBuffer = CurrentCommandBuffer;

        // Bind the vertex buffer before SetDrawingState, which emits the dynamic vertex input (the SetVertexBuffer()+Draw()
        // order).
        BindVertexBuffer(commandBuffer, vertexBuffer);

        SetDrawingState(commandBuffer);

        commandBuffer.Draw(vertexCount, instanceCount, 0, 0);
    }

    // --- GPU-driven geometry (compute amplification -> indirect draw) ---------------------------------------------
    // Building blocks for the stroke/line compute pipeline: a compute pass writes vertices + a draw-args buffer into
    // SSBOs, a barrier makes those writes visible, then an indirect draw consumes them. The amount of geometry is
    // decided on the GPU, so the CPU never re-tessellates per frame.

    /// <summary>Dispatches the currently-bound compute shader. The compute pass (its shader + resource bindings) must
    /// be applied first, just as a draw needs an effect pass. Record this OUTSIDE a dynamic-rendering pass.</summary>
    public void Dispatch(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1)
    {
        RefuseWhileIssuingAside(nameof(Dispatch));
        CurrentCommandBuffer.Dispatch(groupCountX, groupCountY, groupCountZ);
    }

    /// <summary>Indirect draw: vertexCount/instanceCount/firstVertex/firstInstance come from <paramref name="indirectBuffer"/>
    /// (an array of VkDrawIndirectCommand, 16 bytes each), so a compute pass can size the draw on the GPU.
    /// </summary>
    public void DrawIndirect(IBuffer vertexBuffer, IBuffer indirectBuffer, uint drawCount = 1, uint stride = 16)
    {
        CheckIndirect(indirectBuffer, 0, drawCount, stride);
        CheckDrawKind(isMeshTaskDraw: false);
        if (_hashing)
        {
            HashDrawState();
            Hash(0xD4);
            HashBuffer(vertexBuffer);
            HashBuffer(indirectBuffer);
            Hash(((ulong)drawCount << 32) | stride);
            if (_swallowing)
            {
                _stateInitialized = true;
                return;
            }
        }

        var commandBuffer = CurrentCommandBuffer;
        SetDrawingState(commandBuffer);
        BindVertexBuffer(commandBuffer, vertexBuffer);
        commandBuffer.DrawIndirect(indirectBuffer.GetBuffer(), 0, drawCount, stride);
    }

    // What Vulkan asks of an indirect draw, refused here with a reason rather than left to the driver: as many draws as the
    // device takes at once, commands on four-byte boundaries, a stride a command fits in, and every command inside the
    // buffer.
    private void CheckIndirect(IBuffer indirectBuffer, ulong offset, uint drawCount, uint stride)
    {
        if (drawCount > MainDevice.MaxDrawIndirectCount)
        {
            throw new InvalidOperationException(
                $"{drawCount} draws at once is past the device's {MainDevice.MaxDrawIndirectCount}" +
                (MainDevice.IsMultiDrawIndirectEnabled ? "" : " - multiDrawIndirect is not enabled"));
        }

        if (offset % 4 != 0) throw new ArgumentException($"An indirect offset of {offset} is not a multiple of 4.", nameof(offset));
        if (drawCount > 1 && (stride < 16 || stride % 4 != 0))
            throw new ArgumentException($"A stride of {stride} holds no command of 16 bytes on a 4-byte boundary.", nameof(stride));
        if (drawCount > 0 && offset + (drawCount - 1) * (ulong)stride + 16 > indirectBuffer.TotalSize)
            throw new ArgumentException($"{drawCount} commands from {offset} reach past the buffer's {indirectBuffer.TotalSize} bytes.",
                nameof(drawCount));
    }

    public void DrawIndirect(IBuffer indirectBuffer, ulong offset, uint drawCount, uint stride = 16)
    {
        if (CurrentEffectPass == null)
        {
            throw new ArgumentNullException("Effect pass should be applied before executing draw");
        }

        if (drawCount == 0) return;
        CheckIndirect(indirectBuffer, offset, drawCount, stride);

        CheckDrawKind(isMeshTaskDraw: false);
        if (_hashing)
        {
            HashDrawState();
            Hash(0xD6);
            HashBuffer(indirectBuffer);
            Hash(offset);
            Hash(((ulong)drawCount << 32) | stride);
            if (_swallowing)
            {
                _stateInitialized = true;
                return;
            }
        }

        var commandBuffer = CurrentCommandBuffer;
        SetDrawingState(commandBuffer);
        commandBuffer.DrawIndirect(indirectBuffer.GetBuffer(), offset, drawCount, stride);
    }

    /// <summary>Buffer memory barrier on the current frame's command buffer (synchronization2). Used to make a compute
    /// SSBO write visible to a later read - e.g. compute write -> vertex-attribute / indirect-command read.
    /// </summary>
    public void BufferBarrier(IBuffer buffer, PipelineStages srcStage, MemoryAccess srcAccess,
        PipelineStages dstStage, MemoryAccess dstAccess)
    {
        // BufferMemoryBarrier2 takes the raw interop flag types, which implicitly convert from ulong; the values are
        // Vulkan's own.
        var barrier = new BufferMemoryBarrier2
        {
            SrcStageMask = (ulong)srcStage,
            SrcAccessMask = (ulong)srcAccess,
            DstStageMask = (ulong)dstStage,
            DstAccessMask = (ulong)dstAccess,
            SrcQueueFamilyIndex = ~0U,
            DstQueueFamilyIndex = ~0U,
            Buffer = buffer.GetBuffer(),
            Offset = 0,
            Size = ~0UL,   // VK_WHOLE_SIZE
        };
        var dependencyInfo = new DependencyInfo
        {
            PBufferMemoryBarriers = new[] { barrier },
            BufferMemoryBarrierCount = 1,
        };
        RefuseWhileIssuingAside(nameof(BufferBarrier));
        CurrentCommandBuffer.PipelineBarrier2(dependencyInfo);
    }

    public CommandBuffer BeginSingleTimeCommand()
    {
        // Held across the whole single-time scope (until EndSingleTimeCommand): serializes command-pool access AND the
        // queue submit in EndSingleTimeCommand against the main render submit and other uploads
        // (see MainGraphicsDevice.SubmissionLock).
        MainDevice.SubmissionLock.Enter();
        try
        {
            return LogicalDevice.BeginSingleTimeCommand(TransferCommandPool);
        }
        catch
        {
            // No command buffer, no scope to end: the lock is not left held against every other submit.
            MainDevice.SubmissionLock.Exit();
            throw;
        }
    }

    /// <summary>Gives back a single-time scope begun but not to be submitted - what recorded into it threw: its command
    /// buffer freed, the submission lock released.</summary>
    public void AbandonSingleTimeCommand(CommandBuffer commandBuffer)
    {
        try
        {
            LogicalDevice.FreeCommandBuffers(TransferCommandPool, 1, commandBuffer);
        }
        finally
        {
            MainDevice.SubmissionLock.Exit();
        }
    }

    public void EndSingleTimeCommand(CommandBuffer commandBuffer)
    {
        Result submitted;
        Result waited;
        Fence fence = null;
        try
        {
            // A buffer that failed to end - out of memory - is not executable: never submitted.
            submitted = commandBuffer.EndCommandBuffer();
            if (submitted == Result.Success)
            {
                fence = LogicalDevice.CreateFence(new FenceCreateInfo());
                var submitInfo = new SubmitInfo2
                {
                    CommandBufferInfoCount = 1,
                    PCommandBufferInfos = new[] { new CommandBufferSubmitInfo { CommandBuffer = commandBuffer } }
                };
                lock (GraphicsQueueLock)
                {
                    submitted = GraphicsQueue.QueueSubmit2(1, submitInfo, fence);
                }
            }

            waited = submitted == Result.Success
                ? LogicalDevice.WaitForFences(1, fence, true, ulong.MaxValue)
                : submitted;
            if (submitted == Result.Success && waited != Result.Success)
            {
                // The wait failed, not the work: it may still run, reading what is freed below.
                DeviceWaitIdle();
            }
        }
        finally
        {
            // Out of memory on the way leaves neither the command buffer nor the lock behind.
            LogicalDevice.FreeCommandBuffers(TransferCommandPool, 1, commandBuffer);
            if (fence != null)
            {
                LogicalDevice.DestroyFence(fence);
            }

            MainDevice.SubmissionLock.Exit();
        }

        MainDevice.Observe(submitted);
        MainDevice.Observe(waited);
    }

    public void Destroy(Adamantium.Vulkan.Core.Buffer buffer)
    {
        buffer?.Destroy(LogicalDevice);
    }

    public void Destroy(DeviceMemory deviceMemory)
    {
        deviceMemory?.FreeMemory(LogicalDevice);
    }

    public void Destroy(Image image)
    {
        image?.Destroy(LogicalDevice);
    }

    public void Destroy(ImageView imageView)
    {
        imageView?.Destroy(LogicalDevice);
    }

    public void Destroy(SwapchainKHR swapchain)
    {
        swapchain.Destroy(LogicalDevice);
    }
    
    public void Destroy(Semaphore semaphore)
    {
        LogicalDevice?.DestroySemaphore(semaphore);
    }

    public nuint MapMemory(DeviceMemory memory, ulong offset, ulong size, MemoryMapFlagBits flags)
    {
        return LogicalDevice.MapMemory(memory, offset, size, flags);
    }

    public void UnmapMemory(DeviceMemory memory)
    {
        LogicalDevice.UnmapMemory(memory);
    }

    public SamplerState CreateSampler(SamplerCreateInfo samplerInfo, string name)
    {
        return SamplerState.New(name, samplerInfo);
    }

    internal Semaphore GetImageAvailableSemaphoreForCurrentFrame()
    {
        return ImageAvailableSemaphores[CurrentFrame];
    }

    internal Semaphore GetRenderFinishedSemaphoreForCurrentFrame()
    {
        //Log.Logger.Debug($"Current frame index in GetRenderFinishedSemaphoreForCurrentFrame: {CurrentFrame}");
        return RenderFinishedSemaphores[CurrentFrame];
    }

    public static implicit operator Device(VulkanGraphicsDevice device)
    {
        return device.LogicalDevice;
    }

    public event EventHandler SurfaceSizeChanged;

    protected void OnSurfaceSizeChanged()
    {
        SurfaceSizeChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void Dispose(bool disposeManagedResources)
    {
        base.Dispose(disposeManagedResources);

        lock (_madeShaders)
        {
            foreach (var handle in _madeShaders.Values)
            {
                DestroyShader(handle);
            }

            _madeShaders.Clear();
        }

        if (_holdsGraphicsQueue)
        {
            _holdsGraphicsQueue = false;
            MainDevice.ReturnGraphicsQueue(_graphicsQueueIndex);
        }

        if (IsResourceLoaderDevice)
        {
            Log.Logger.Debug("Disposing Resource loading device");
            LogicalDevice?.FreeCommandBuffers(GraphicsCommandPool, (uint)commandBuffers.Length, commandBuffers);
            LogicalDevice?.DestroyCommandPool(GraphicsCommandPool);
            LogicalDevice?.DestroyCommandPool(TransferCommandPool);
        }
        else
        {
            Log.Logger.Debug("Disposing render device");
            foreach (var effect in MainDevice.ShaderHotReload.GetEffects(this))
            {
                effect.Dispose();
            }

            // Counted by their OWN arrays, not by the command buffers': the three are created together but nothing keeps
            // their lengths tied, and freeing a fence per command buffer is how a device came to be destroyed with its
            // fences still alive.
            if (ImageAvailableSemaphores != null)
                foreach (var semaphore in ImageAvailableSemaphores) LogicalDevice?.DestroySemaphore(semaphore);

            if (InFlightFences != null)
                foreach (var fence in InFlightFences) LogicalDevice?.DestroyFence(fence);

            LogicalDevice?.FreeCommandBuffers(GraphicsCommandPool, (uint)commandBuffers.Length, commandBuffers);
            FreeRetiredRecordings();
            FreeAsideBuffers();
            DestroyGpuTimestamps();
            LogicalDevice?.DestroyCommandPool(GraphicsCommandPool);
            // CreateCommandPool makes TWO pools for every device - graphics and transfer. The render path destroyed only
            // the first, so every render device left a transfer pool behind on the logical device.
            LogicalDevice?.DestroyCommandPool(TransferCommandPool);
        }

        // Snapshot: each Dispose() now calls RemoveResource, which mutates the set.
        GraphicsResource[] resources;
        lock (_graphicsResourcesLock)
        {
            resources = _graphicsResources.ToArray();
        }

        foreach (var disposableObject in resources)
        {
            if (disposableObject.IsDisposed) continue;

            disposableObject?.Dispose();
        }

        // The device-memory allocator is SHARED and owned by the main device (disposed with it) - a render/resource
        // device must not dispose it here.
        lock (_graphicsResourcesLock)
        {
            _graphicsResources.Clear();
        }
    }

    internal static IGraphicsDevice Create(MainGraphicsDevice device, GraphicsDeviceType deviceType)
    {
        return new VulkanGraphicsDevice(device, deviceType);
    }
}
