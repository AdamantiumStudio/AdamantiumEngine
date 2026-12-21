using System;
using System.Collections.Generic;
using Adamantium.Core;
using Adamantium.Core.Shared;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using Adamantium.Vulkan.Core.Interop;
using Buffer = Adamantium.Vulkan.Core.Buffer;
using EffectTechnique = Adamantium.Graphics.Core.EffectsFramework.EffectTechnique;
using Image = Adamantium.Vulkan.Core.Image;

namespace Adamantium.Graphics.Core;

public interface IDrawableDevice
{
    /// <summary>Begins the frame; <paramref name="beforeRenderPass"/> runs before its pass opens: uploads, compute work.</summary>
    bool BeginDraw(float depth = 0f, uint stencil = 0, Action beforeRenderPass = null);

    /// <summary>Why the last <see cref="BeginDraw"/> returned false (a device/surface error), else null.</summary>
    string LastFrameError { get; }

    /// <summary>Opens a rendering pass on the targets set; <paramref name="keepDepth"/> clears the colors but loads the
    /// depth the buffer holds, for a pass tested against a scene drawn before.</summary>
    void BeginRendering(bool continueRendering = false, float depth = 0f, uint stencil = 0, bool keepDepth = false);

    /// <summary>Draws from here into what <paramref name="description"/> names, at its target origin, until <see cref="EndRendering"/>, the rendering open before set aside; its viewports and scissors are set after, by the caller.</summary>
    void BeginRendering(in RenderingDescription description);

    /// <summary>Ends the rendering <see cref="BeginRendering(in RenderingDescription)"/> began, leaves its targets to be read by shaders, and goes on with the rendering set aside as it was: its targets, depth, samples, target origin, viewports and scissors.</summary>
    void EndRendering();

    /// <summary>Copies <paramref name="from"/> of <paramref name="source"/>, drawn into, scaled over <paramref name="into"/> of <paramref name="target"/>'s first level, read by shaders before and after; drawing goes on.</summary>
    void CopyRegion(ITexture source, Rectangle<int> from, ITexture target, Rectangle<int> into, TextureFilter filter);

    /// <summary>Copies the whole of <paramref name="source"/>, drawn into, over the whole of <paramref name="target"/> to be shown; the source is left to be drawn into again.</summary>
    void BlitImage(ITexture source, ITexture target);
    
    void EndDraw();

    void Submit();

    void FrameEnded();

    /// <summary>Blocks until the device has completed all pending work (e.g. before reading a target back).</summary>
    GraphicsResult DeviceWaitIdle();

    /// <summary>Blocks until every frame THIS device still has in flight has retired. The VkDevice is shared by every
    /// window and by the resource loader, so <see cref="DeviceWaitIdle"/> to rebuild one window's swapchain also stops
    /// the other windows and any upload in progress; this waits on this device's own frame fences and nothing else.</summary>
    GraphicsResult WaitForFramesInFlight(ulong timeout);

    void Draw(ulong vertexCount, uint instanceCount, uint firstVertex = 0, uint firstInstance = 0);

    /// <summary>Binds <paramref name="vertexBuffer"/> and draws <paramref name="vertexCount"/> vertices, with no index buffer.</summary>
    void Draw(IBuffer vertexBuffer, uint vertexCount, uint instanceCount = 1);

    void DrawIndexed(IBuffer vertexBuffer, IBuffer indexBuffer, uint instanceCount = 1, uint indexCount = 0);

    /// <summary>Draws what <see cref="IDynamicStateDevice.SetVertexBuffers"/> and
    /// <see cref="IDynamicStateDevice.SetIndexBuffer"/> bound.</summary>
    void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0, int vertexOffset = 0,
        uint firstInstance = 0);

    /// <summary>Draws with the applied mesh pass: launches this many workgroups of its task shader, or of its mesh
    /// shader when it has no task shader.</summary>
    /// <exception cref="ArgumentOutOfRangeException">More workgroups than the device's limits for that stage.</exception>
    void DrawMeshTasks(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1);
}

public interface IDestroyableDevice
{
    void Destroy(Buffer buffer);
    void Destroy(DeviceMemory deviceMemory);
    void Destroy(Image image);
    void Destroy(ImageView imageView);
    void Destroy(Semaphore semaphore);
}

public interface IDynamicStateDevice
{
    bool DepthTestEnabled { get; set; }
    
    bool PrimitiveRestartEnable { get; set; }
    
    bool ColorBlendEnabled { get; set; }
    
    ColorWriteMask ColorComponentFlags { get; set; }
    
    MSAALevel MSAALevel { get; set; }
        
    bool AlphaToCoverageEnable { get; set; }
    
    FillMode PolygonMode { get; set; }

    CullMode CullMode { get; set; }
    
    bool IsWireFrame { get; set; }
        
    uint[] SampleMask { get; set; }

    Single LineWidth { get; set; }

    WindingOrder FrontFace { get; set; }

    /// <summary>How many control points make one patch of a <see cref="PrimitiveType.PatchList"/>: what
    /// a tessellated pass draws. From 1 to the device's maxTessellationPatchSize, and the size of the input patch of
    /// the pass's hull shader.</summary>
    uint PatchControlPoints { get; set; }

    /// <summary>Where the domain shader's tessellation coordinates start: the corner of the domain at (0, 0).</summary>
    TessellationOrigin TessellationDomainOrigin { get; set; }

    BlendEquation ColorBlendEquation { get; set; }

    /// <summary>How each color target blends, in the order they were set, when they blend apart; null, or a target past
    /// its end, blends by <see cref="ColorBlendEquation"/>.</summary>
    BlendEquation[] TargetBlendEquations { get; set; }
    
    bool DepthWriteEnable { get; set; }

    CompareFunction DepthCompareFunction { get; set; }

    bool DepthBoundsTestEnabled { get; set; }
        
    bool DepthBiasEnabled { get; set; }

    /// <summary>The depth added to every fragment while <see cref="DepthBiasEnabled"/>, in the depth buffer's smallest
    /// steps; negative brings it nearer.</summary>
    float DepthBiasConstantFactor { get; set; }

    /// <summary>The depth added per unit of the polygon's depth slope while <see cref="DepthBiasEnabled"/>.</summary>
    float DepthBiasSlopeFactor { get; set; }

    /// <summary>The bias's limit in depth, 0 for none: positive caps a positive bias, negative a negative one. Ignored
    /// unless the device enabled depthBiasClamp.</summary>
    float DepthBiasClamp { get; set; }

    /// <summary>Whether draws hold each fragment's depth to the depth range instead of clipping at the near and far
    /// planes; only where <see cref="MainGraphicsDevice.IsDepthClampEnabled"/>.</summary>
    bool DepthClampEnable { get; set; }

    bool StencilTestEnabled { get; set; }

    /// <summary>Stencil comparison, the value compared against, and what a passing fragment writes back - for marking
    /// COVERAGE: one pass writes its reference where it drew, a later pass draws only where the mark is absent.</summary>
    CompareFunction StencilCompareOp { get; set; }

    StencilOperation StencilPassOp { get; set; }

    uint StencilReference { get; set; }

    uint StencilWriteMask { get; set; }



    bool LogicOperationsEnabled { get; set; }
        
    LogicOperation LogicOperation { get; set; }

    public void SetViewports(params System.ReadOnlySpan<Viewport<float>> viewports);

    public void SetScissors(params System.ReadOnlySpan<Rectangle<int>> scissors);

    /// <summary>The viewports set last, in the coordinates they were given in: a view of the device's own, not a copy,
    /// valid until they are set again.</summary>
    System.ReadOnlySpan<Viewport<float>> CurrentViewports { get; }

    /// <summary>The scissors set last, in the coordinates they were given in: a view of the device's own, not a copy,
    /// valid until they are set again.</summary>
    System.ReadOnlySpan<Rectangle<int>> CurrentScissors { get; }

    bool RasterizerDiscardEnabled { get; set; }

    /// <summary>Whether there is a depth attachment to borrow at all.</summary>
    bool HasDepthAttachment { get; }

    /// <summary>Resets depth only, not stencil, to <paramref name="depth"/> inside one rectangle of the attachment,
    /// mid-pass; the rectangle is in the coordinates scissors are given in. By default the farthest a scene's depth has:
    /// 0, the depth being reversed.</summary>
    void ClearDepthInRect(Rectangle<int> area, float depth = 0f);

    /// <summary>Suspends the render pass mid-frame, so transfer work goes into the same command buffer. Pair with
    /// <see cref="ResumeRendering"/>.</summary>
    void SuspendRendering();

    /// <summary>Re-opens the pass <see cref="SuspendRendering"/> suspended, keeping what the target holds and the depth it wrote.</summary>
    void ResumeRendering();

    /// <summary>Dispatches the bound compute shader; recorded outside a rendering pass.</summary>
    void Dispatch(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1);

    /// <summary>Records work on the card that belongs to no frame - effects applied, dispatches, barriers - into a
    /// command buffer of its own and submits it at once. Gives the value <see cref="IsAsideDone"/> is true at once the
    /// work is done.</summary>
    ulong SubmitCompute(System.Action record);

    /// <summary>Whether the work <see cref="SubmitCompute"/> gave <paramref name="value"/> for is done on the card.</summary>
    bool IsAsideDone(ulong value);

    /// <summary>A draw whose four counts come from <paramref name="indirectBuffer"/>, 16 bytes each.</summary>
    void DrawIndirect(IBuffer vertexBuffer, IBuffer indirectBuffer, uint drawCount = 1, uint stride = 16);

    /// <summary><paramref name="drawCount"/> draws whose counts come from <paramref name="indirectBuffer"/> from
    /// <paramref name="offset"/> on (four counts, 16 bytes each), with no vertex buffer: for passes that read
    /// their vertices by address. More than one draw, or a draw naming a first instance other than zero, needs
    /// <see cref="MainGraphicsDevice.IsMultiDrawIndirectEnabled"/>; at most <see cref="MainGraphicsDevice.MaxDrawIndirectCount"/>
    /// draws at once.</summary>
    void DrawIndirect(IBuffer indirectBuffer, ulong offset, uint drawCount, uint stride = 16);

    /// <summary>A buffer memory barrier on the current frame's command buffer.</summary>
    void BufferBarrier(IBuffer buffer, PipelineStages srcStage, MemoryAccess srcAccess,
        PipelineStages dstStage, MemoryAccess dstAccess);

    /// <summary>Where the top-left corner of the target being drawn into lies in the coordinates viewports and scissors
    /// are given in; zero unless the target holds one region of the surface.</summary>
    NativePoint TargetOrigin { get; set; }

    void SetRenderTargets(params IRenderTarget[] renderTargets);

    void SetDepthBuffer(IDepthStencilBuffer depthBuffer);
    
    void SetVertexBuffer(IBuffer vertexBuffer);

    void SetIndexBuffer(IBuffer indexBuffer);

    void SetVertexBuffers(params ReadOnlySpan<IBuffer> vertexBuffers);
    
    Queue GraphicsQueue { get; }

    /// <summary>The lock every submit and present on <see cref="GraphicsQueue"/> goes under: another device may hold the
    /// same queue.</summary>
    object GraphicsQueueLock { get; }

    IRenderTarget CurrentRenderTarget { get; }
    
    IDepthStencilBuffer CurrentDepthStencilBuffer { get; }
    
    UInt32 CurrentFrame { get; }
}

public unsafe interface IGraphicsDevice : IDrawableDevice, IDynamicStateDevice, IDestroyableDevice, IDisposable
{
    Guid DeviceId { get; }
    
    uint MaxFramesInFlight { get; }

    /// <summary>Frames this device has BEGUN, counted after each one's fence wait. Deferred disposal reads it to know
    /// when whatever was in flight at hand-over time has certainly retired. Zero on a device that never draws.</summary>
    ulong FrameTicket { get; }

    /// <summary>Whether every frame this device has submitted has finished on the GPU, and its compute of no frame too
    /// (<see cref="IDynamicStateDevice.SubmitCompute"/>), so nothing it recorded can still be read. A device that is not
    /// drawing - an off-screen one between two bakes - answers true.</summary>
    bool HasNoFramesInFlight { get; }

    void AddResource(GraphicsResource resource);

    /// <summary>Unregisters a resource (called from its Dispose) so it stops being rooted by the device.</summary>
    void RemoveResource(GraphicsResource resource);

    /// <summary>Adds the resources registered with this device and not yet disposed to <paramref name="into"/>.</summary>
    void CollectResources(List<GraphicsResource> into);

    void AddToDeferDisposeQueue(IDisposable obj);

    /// <summary>Copies <paramref name="data"/> into this frame's upload pages and gives the copy's device address, for a
    /// shader to read through a pointer. It lives as long as the frame's constants do. The address differs every frame,
    /// so a draw a recording replays must not take it: the replay would never match its recording.</summary>
    ulong UploadFrameData<T>(ReadOnlySpan<T> data) where T : unmanaged;

    /// <summary>Writes <paramref name="regions"/> into <paramref name="texture"/> in this frame, from its upload pages, on
    /// the current command buffer - no wait, unlike <see cref="UpdateTextureRegions"/>: what changes every frame, a
    /// surface worked out on the CPU, every mip level of it given. Outside rendering; shaders read it after.</summary>
    void UploadFrameTexture(ITexture texture, IReadOnlyList<TextureRegionUpdate> regions);

    IEffectResourceLinker CreateEffectResourceLinker();
    
    IEffectPass CreateEffectPass(Logger logger, Effect effect, EffectTechnique technique, EffectData.Pass pass, string name);

    /// <summary>The shaders of <paramref name="pass"/> for these Y'CbCr conversions, unmade until their Create; <see cref="MainGraphicsDevice.EffectPassShaders"/> shares them.</summary>
    IEffectPassShaders CreateEffectPassShaders(EffectData data, EffectData.Pass pass, string effectName,
        string techniqueName, string passName, YCbCrConversion[] conversions);

    CommandBuffer CurrentCommandBuffer { get; }

    /// <summary>Whether this device can record draws with <see cref="BeginRecording"/> and execute them in its pass.</summary>
    bool SupportsRecordedCommands { get; }

    ulong VideoMemorySize { get; }

    /// <summary>Compiles the application's shaders before anything is shown; returns once they are known compiled.</summary>
    void EnsureShadersCompiled();

    int ShaderCompileResultsVersion { get; }

    /// <summary>GPU time of the last finished frame, from its first command to its last, in milliseconds; work other
    /// queues ran in between counts too. 0 when the device cannot time.</summary>
    double LastGpuFrameMs { get; }

    double LastFenceWaitMs { get; }

    /// <summary>Sends the draws that follow into a secondary command buffer for this frame slot instead of the frame's
    /// own, until <see cref="EndRecording"/>: <paramref name="into"/> recorded over when it is this device's recording for
    /// this slot, else a new one. Only inside the render pass, and only draws: nothing that ends the pass or changes its
    /// target.</summary>
    IRecordedCommands BeginRecording(IRecordedCommands into);

    /// <summary>Ends the recording <see cref="BeginRecording"/> started; the draws go to the frame's buffer again. Gives
    /// the fingerprint of what was recorded, the same <see cref="EndFingerprint"/> gives for the same draws.</summary>
    ulong EndRecording();

    /// <summary>Takes the draws that follow as a fingerprint only, issuing none of them, until <see cref="EndFingerprint"/>:
    /// what a recording of them would hold - shaders, constants by content, resources, state, draw arguments.</summary>
    void BeginFingerprint();

    /// <summary>Ends the fingerprint <see cref="BeginFingerprint"/> started and gives it. The viewport and scissor are the
    /// ones the draws left, as after executing a recording of them.</summary>
    ulong EndFingerprint();

    /// <summary>Executes recorded draws in the frame's render pass. They must be recorded for this frame slot.</summary>
    void ExecuteRecorded(IRecordedCommands commands);

    /// <summary>
    /// Records a short piece of work with <paramref name="record"/> and submits it at once, ahead of the frame: it waits
    /// for <paramref name="wait"/> to reach <paramref name="waitValue"/> and signals each of <paramref name="signals"/> as
    /// soon as it is done, not when the whole frame is. Outside a render pass. Anything but Success means nothing was
    /// submitted and nothing will be signaled.
    /// </summary>
    Result SubmitAside(Action<CommandBuffer> record, Semaphore wait, PipelineStageFlagBits2 waitStage, ulong waitValue,
        IReadOnlyList<SemaphoreSignal> signals);

    /// <summary>As the other <c>SubmitAside</c>, waiting for each of <paramref name="waits"/>.</summary>
    Result SubmitAside(Action<CommandBuffer> record, IReadOnlyList<SemaphoreWait> waits,
        IReadOnlyList<SemaphoreSignal> signals);

    /// <summary>Register a semaphore the next <see cref="IDrawableDevice.Submit"/> must wait on (timelineValue=0 for
    /// binary).</summary>
    void AddWaitSemaphore(Semaphore semaphore, PipelineStageFlagBits2 stage, ulong timelineValue = 0);

    /// <summary>Register a semaphore the next <see cref="IDrawableDevice.Submit"/> must signal (timelineValue=0 for
    /// binary).</summary>
    void AddSignalSemaphore(Semaphore semaphore, ulong timelineValue = 0);

    /// <summary>A timeline semaphore at 0: what work on one queue signals and work on another waits for. Let go of with
    /// Destroy.</summary>
    Semaphore CreateTimelineSemaphore();

    /// <summary>The value the GPU has brought <paramref name="timeline"/> to so far.</summary>
    ulong TimelineValueOf(Semaphore timeline);

    /// <summary>The next submit waits for the timeline to reach the value before the stage.</summary>
    void WaitForTimeline(TimelineSemaphore timeline, ulong value, PipelineStages stage);

    /// <summary>The next submit brings the timeline to the value once its work is done.</summary>
    void SignalTimeline(TimelineSemaphore timeline, ulong value);

    /// <summary>Copies <paramref name="source"/>, of one sample, drawn into and left as an attachment - a target, or the
    /// texture a target of many samples is resolved into - into the first level of one <paramref name="layer"/> of
    /// <paramref name="target"/> - a face of a cube, or a plain texture's only one - which is read by shaders before and
    /// after; the source is left an attachment again. Outside rendering.</summary>
    void CopyIntoLayer(ITexture source, ITexture target, uint layer);

    /// <summary>Copies <paramref name="source"/> - texels of <paramref name="target"/>'s format, row after row and, of a
    /// volume, slice after slice, with nothing between, written on the card before or by a shader - into the first level
    /// of <paramref name="target"/>'s first layer, then makes every level below it from it; what the target held is let
    /// go, and it is read by shaders after. Outside rendering - a generation's work among it (<see cref="IDynamicStateDevice.SubmitCompute"/>). The
    /// buffer is made to be copied from and holds the whole first level; the target is made to be copied into, and from
    /// as well when it has levels below the first, in a format that filters linearly.</summary>
    /// <exception cref="ArgumentException">The buffer is not made to be copied from, or holds less than the level.
    /// </exception>
    void CopyIntoTexture(IBuffer source, ITexture target);

    /// <summary>Makes every level of <paramref name="texture"/> below the first, in every layer, from the one above, read by shaders before and after; drawing goes on.</summary>
    void FillMipmaps(ITexture texture);

    /// <summary>Transitions <paramref name="target"/> to be drawn into anew: what it held is let go.</summary>
    void TransitionToRenderTarget(IRenderTarget target);

    /// <summary>Transitions <paramref name="target"/>, drawn into, to be read by a shader: the texture it resolves into, and with <paramref name="everySample"/> its own samples too.</summary>
    void TransitionToShaderRead(IRenderTarget target, bool everySample = false);

    /// <summary>Transitions <paramref name="target"/>, read before, to be blended over what it holds.</summary>
    void TransitionToBlend(IRenderTarget target);

    /// <summary>Makes the depth one pass wrote visible to the next that loads it.</summary>
    void PreserveDepthBetweenPasses();

    /// <summary>The depth buffer, of many samples, resolved into <paramref name="into"/> as each rendering into it ends,
    /// for <see cref="CopyDepthBuffer"/> this frame: before the rendering begins. Nothing for a buffer of one sample,
    /// which is copied.</summary>
    void ResolveDepthInto(IDepthStencilBuffer into);

    /// <summary>The depth drawn so far into <paramref name="into"/> - a buffer made to be read, of the depth buffer's
    /// format and size - and left for a shader to read through its <see cref="IDepthStencilBuffer.DepthTexture"/>; of
    /// many samples, the first, resolved as the rendering ended (<see cref="ResolveDepthInto"/>), which stops resolving.
    /// Outside rendering, between <see cref="IDynamicStateDevice.SuspendRendering"/> and
    /// <see cref="IDynamicStateDevice.ResumeRendering"/>.</summary>
    void CopyDepthBuffer(IDepthStencilBuffer into);

    nuint MapMemory(DeviceMemory memory, ulong offset, ulong size, MemoryMapFlagBits flags);

    public void UnmapMemory(DeviceMemory memory);
    
    public IEffectPass CurrentEffectPass { get; set; }

    CommandBuffer BeginSingleTimeCommand();

    /// <summary>Gives back a single-time scope begun but not to be submitted: its command buffer freed, the submission
    /// lock released.</summary>
    void AbandonSingleTimeCommand(CommandBuffer commandBuffer);

    void EndSingleTimeCommand(CommandBuffer commandBuffer);

    Color ClearColor { get; set; }
    
    Device LogicalDevice { get; }
    
    GraphicsAdapter Adapter { get; }
    
    GraphicsPresenter Presenter { get; set; }

    // True only after THIS frame acquired + submitted: reset false at BeginDraw start, set true after a successful
    // Submit (which early-returns if the command buffer never started, i.e. acquire failed / the frame was skipped).
    // The present path gates on it so a skipped/aborted frame during resize never presents a stale/unacquired image.
    bool CanPresent { get; }

    /// <summary>Whether this frame holds a swapchain image. It is acquired in EndDraw - the frame renders offscreen and
    /// needs the image only for the blit - so a caller must ask before blitting or presenting.</summary>
    bool HasSwapchainImage { get; }

    /// <summary>Holds this frame back, when asked before EndDraw: no swapchain image is acquired and nothing is presented,
    /// so the window keeps showing the last frame, while the frame's work is still submitted. For a frame drawn
    /// incomplete that the next one draws whole. A render-target presenter owns its image, so its frame is kept.</summary>
    void WithholdFrame();

    /// <summary>Whether this frame is held back (<see cref="WithholdFrame"/>): set by EndDraw, so a caller can draw the next
    /// one at once where nobody will ask for it - a one-shot render into a texture.</summary>
    bool FrameWithheld { get; }

    MainGraphicsDevice MainDevice { get; }

    IDescriptorManager DescriptorManager { get; }

    int RegisteredResourceCount { get; }

    Fence GetCurrentFence();

    PrimitiveType PrimitiveTopology { get; set; }
    
    /// <summary>The structure of the vertices drawn, the first buffer's when there are several; null for none.</summary>
    Type VertexType { get; set; }

    /// <summary>The structure of each vertex buffer, as <see cref="SetVertexTypes"/> was given them.</summary>
    ReadOnlySpan<Type> VertexTypes { get; }

    /// <summary>A vertex structure for each buffer of <see cref="IDynamicStateDevice.SetVertexBuffers"/>, in their
    /// order - a mesh's vertices and,
    /// marked <see cref="Vertices.PerInstanceDataAttribute"/>, what differs between its instances. The shader's inputs are
    /// the fields of the first, then of the next.</summary>
    void SetVertexTypes(params ReadOnlySpan<Type> vertexTypes);

    IDepthStencilBuffer CreateDepthBuffer(uint width,
        uint height, 
        DepthFormat format, 
        MSAALevel msaa,
        TextureAspects imageAspect = TextureAspects.Depth,
        string name = "");
    
    IRenderTarget CreateRenderTarget(UInt32 width, 
        UInt32 height, 
        MSAALevel msaa, 
        SurfaceFormat format, 
        TextureUsage usage = TextureUsage.CopySource,
        TextureLayout desiredLayout = TextureLayout.ColorTarget,
        string name = "");

    /// <summary>The image of <paramref name="texture"/> on this device, not made yet.</summary>
    ITextureImplementation CreateTextureImplementation(ITexture texture);

    /// <summary>The memory of <paramref name="buffer"/> on this device, not made yet.</summary>
    IBufferImplementation CreateBufferImplementation(IBuffer buffer);

    ITexture CreateTextureFromImage(Image image,
        UInt32 width, 
        UInt32 height, 
        MSAALevel msaa, 
        SurfaceFormat format, 
        TextureUsage usage = TextureUsage.CopySource,
        TextureLayout desiredLayout = TextureLayout.ColorTarget,
        string name = "");

    ITexture CreateTexture(TextureDescription description, byte[] pixelData);

    /// <summary>One texture whose ARRAY LAYERS are <paramref name="layers"/> (all the same size), uploaded in a single
    /// staging buffer and a single copy - an animation's frames, selected in the shader by layer.</summary>
    ITexture CreateTextureArray(TextureDescription description, IReadOnlyList<byte[]> layers);

    /// <summary>Writes <paramref name="regions"/> into an existing texture in one staging buffer and one copy, leaving
    /// the rest of it as it was - atlas cells, map tiles.</summary>
    void UpdateTextureRegions(ITexture texture, IReadOnlyList<TextureRegionUpdate> regions);

    /// <summary>Imports an externally produced shared surface zero-copy and returns it as a sampleable texture.
    /// The producer hands off the <paramref name="descriptor"/> after exporting its memory/semaphores.</summary>
    ITexture ImportSharedSurface(SharedSurfaceDescriptor descriptor);

    ISurfaceSharing SurfaceSharing { get; }

    /// <summary>A presenter of the parameters' type, of a kind this device can do.</summary>
    GraphicsPresenter CreatePresenter(PresentationParameters parameters, string name = "");

    /// <summary>Whether the surface of the output's window can be composed with its alpha.</summary>
    bool SurfaceComposesWithAlpha(PresentationParameters parameters);

    void InsertImageMemoryBarrier(CommandBuffer commandBuffer,
        ITexture texture,
        AccessFlagBits2 sourceAccessMask,
        AccessFlagBits2 destinationAccessMask,
        ImageLayout oldLayout,
        ImageLayout newLayout,
        PipelineStageFlagBits2 sourceStageMask,
        PipelineStageFlagBits2 destinationStageMask);

    /// <summary>The same barrier over one range of mip levels.</summary>
    void InsertImageMemoryBarrier(CommandBuffer commandBuffer,
        ITexture texture,
        AccessFlagBits2 sourceAccessMask,
        AccessFlagBits2 destinationAccessMask,
        ImageLayout oldLayout,
        ImageLayout newLayout,
        PipelineStageFlagBits2 sourceStageMask,
        PipelineStageFlagBits2 destinationStageMask,
        uint baseMipLevel,
        uint levelCount);

    void SetObjectDebugName(ulong objectHandle, ObjectType objectType, string name);
}
