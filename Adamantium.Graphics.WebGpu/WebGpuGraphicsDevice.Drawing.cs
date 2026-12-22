using System;
using System.Collections.Generic;
using Adamantium.Core.Shared;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Models;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Mathematics;
using EffectTechnique = Adamantium.Graphics.Core.EffectsFramework.EffectTechnique;

namespace Adamantium.Graphics.WebGpu;

internal sealed partial class WebGpuGraphicsDevice
{
    public string LastFrameError => null;

    public bool HasDepthAttachment => false;

    public ReadOnlySpan<Viewport<float>> CurrentViewports => default;

    public ReadOnlySpan<Rectangle<int>> CurrentScissors => default;

    public NativePoint TargetOrigin { get; set; }

    public IRenderTarget CurrentRenderTarget => null;

    public IDepthStencilBuffer CurrentDepthStencilBuffer => null;

    public uint CurrentFrame => 0;

    public uint MaxFramesInFlight => 1;

    public ulong FrameTicket => 0;

    public bool HasNoFramesInFlight => true;

    public bool SupportsRecordedCommands => false;

    public double LastGpuFrameMs => 0;

    public double LastFenceWaitMs => 0;

    public bool CanPresent => false;

    public bool HasSwapchainImage => false;

    public bool FrameWithheld => false;

    public Type VertexType { get; set; }

    public ReadOnlySpan<Type> VertexTypes => default;

    public bool BeginDraw(float depth = 0f, uint stencil = 0, Action beforeRenderPass = null) => throw NotDrawn();

    public void BeginRendering(bool continueRendering = false, float depth = 0f, uint stencil = 0,
        bool keepDepth = false) => throw NotDrawn();

    public void BeginRendering(in RenderingDescription description) => throw NotDrawn();

    public void EndRendering() => throw NotDrawn();

    public void CopyRegion(ITexture source, Rectangle<int> from, ITexture target, Rectangle<int> into,
        TextureFilter filter) => throw NotDrawn();

    public void BlitImage(ITexture source, ITexture target) => throw NotDrawn();

    public void EndDraw() => throw NotDrawn();

    public void Submit() => throw NotDrawn();

    public void FrameEnded() => throw NotDrawn();

    public void Draw(ulong vertexCount, uint instanceCount, uint firstVertex = 0, uint firstInstance = 0) =>
        throw NotDrawn();

    public void Draw(IBuffer vertexBuffer, uint vertexCount, uint instanceCount = 1) => throw NotDrawn();

    public void DrawIndexed(IBuffer vertexBuffer, IBuffer indexBuffer, uint instanceCount = 1, uint indexCount = 0) =>
        throw NotDrawn();

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0, int vertexOffset = 0,
        uint firstInstance = 0) => throw NotDrawn();

    public void DrawMeshTasks(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1) => throw NotDrawn();

    public void SetViewports(params ReadOnlySpan<Viewport<float>> viewports) => throw NotDrawn();

    public void SetScissors(params ReadOnlySpan<Rectangle<int>> scissors) => throw NotDrawn();

    public void ClearDepthInRect(Rectangle<int> area, float depth = 0f) => throw NotDrawn();

    public void SuspendRendering() => throw NotDrawn();

    public void ResumeRendering() => throw NotDrawn();

    public void Dispatch(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1) => throw NotDrawn();

    public ulong SubmitCompute(Action record) => throw NotDrawn();

    public bool IsAsideDone(ulong value) => throw NotDrawn();

    public void DrawIndirect(IBuffer vertexBuffer, IBuffer indirectBuffer, uint drawCount = 1, uint stride = 16) =>
        throw NotDrawn();

    public void DrawIndirect(IBuffer indirectBuffer, ulong offset, uint drawCount, uint stride = 16) =>
        throw NotDrawn();

    public void BufferBarrier(IBuffer buffer, PipelineStages srcStage, MemoryAccess srcAccess, PipelineStages dstStage,
        MemoryAccess dstAccess)
    {
    }

    public void SetRenderTargets(params IRenderTarget[] renderTargets) => throw NotDrawn();

    public void SetDepthBuffer(IDepthStencilBuffer depthBuffer) => throw NotDrawn();

    public void SetVertexBuffer(IBuffer vertexBuffer) => throw NotDrawn();

    public void SetIndexBuffer(IBuffer indexBuffer) => throw NotDrawn();

    public void SetVertexBuffers(params ReadOnlySpan<IBuffer> vertexBuffers) => throw NotDrawn();

    public void SetVertexTypes(params ReadOnlySpan<Type> vertexTypes) => throw NotDrawn();

    public ulong UploadFrameData<T>(ReadOnlySpan<T> data) where T : unmanaged => throw NotDrawn();

    public IEffectResourceLinker CreateEffectResourceLinker() => throw NotDrawn();

    public IEffectPass CreateEffectPass(Logger logger, Effect effect, EffectTechnique technique, EffectData.Pass pass,
        string name) => throw NotDrawn();

    public IEffectPassShaders CreateEffectPassShaders(EffectData data, EffectData.Pass pass, string effectName,
        string techniqueName, string passName, YCbCrConversion[] conversions) => throw NotDrawn();

    public IRecordedCommands BeginRecording(IRecordedCommands into) => throw NotDrawn();

    public ulong EndRecording() => throw NotDrawn();

    public void BeginFingerprint() => throw NotDrawn();

    public ulong EndFingerprint() => throw NotDrawn();

    public void ExecuteRecorded(IRecordedCommands commands) => throw NotDrawn();

    public void WaitForTimeline(TimelineSemaphore timeline, ulong value, PipelineStages stage)
    {
    }

    public void SignalTimeline(TimelineSemaphore timeline, ulong value) => throw NotDrawn();

    public void CopyIntoLayer(ITexture source, ITexture target, uint layer) => throw NotDrawn();

    public void CopyIntoTexture(IBuffer source, ITexture target) => throw NotDrawn();

    public void FillMipmaps(ITexture texture) => texture.Implementation.FillMipmaps();

    public void TransitionToRenderTarget(IRenderTarget target) => throw NotDrawn();

    public void TransitionToShaderRead(IRenderTarget target, bool everySample = false) => throw NotDrawn();

    public void TransitionToBlend(IRenderTarget target) => throw NotDrawn();

    public void PreserveDepthBetweenPasses()
    {
    }

    public void ResolveDepthInto(IDepthStencilBuffer into) => throw NotDrawn();

    public void CopyDepthBuffer(IDepthStencilBuffer into) => throw NotDrawn();

    public void WithholdFrame() => throw NotDrawn();

    public GraphicsPresenter CreatePresenter(PresentationParameters parameters, string name = "") => throw NotDrawn();

    public bool SurfaceComposesWithAlpha(PresentationParameters parameters) => true;

    private static NotSupportedException NotDrawn() => new("Drawing on WebGPU is not made yet.");
}
