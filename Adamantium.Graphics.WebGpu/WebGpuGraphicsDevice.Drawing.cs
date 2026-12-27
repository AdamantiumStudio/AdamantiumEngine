using System;
using System.Collections.Generic;
using Adamantium.Core.Shared;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.WebGpu.Effects;
using Adamantium.Mathematics;
using Adamantium.WebGpu;
using EffectTechnique = Adamantium.Graphics.Core.EffectsFramework.EffectTechnique;

namespace Adamantium.Graphics.WebGpu;

internal sealed partial class WebGpuGraphicsDevice
{
    private Viewport<float>[] _viewports = [];
    private Rectangle<int>[] _scissors = [];
    private WebGpuVertexLayout _vertexLayout;
    private IBuffer[] _vertexBuffers = [];
    private IBuffer _indexBuffer;
    private WebGpuEffectPassShaders _shaders;
    private GpuBindGroup[] _groups = [];
    private uint[][] _offsets = [];

    private WebGpuEffectPassShaders _drawnShaders;
    private WebGpuPipelineState _drawnState;
    private GpuBindGroup[] _drawnGroups = [];
    private Viewport<float>? _drawnViewport;
    private Rectangle<int>? _drawnScissor;
    private uint? _drawnStencilReference;
    private bool _areBuffersDrawn;
    private bool _isIndexBufferDrawn;

    public ReadOnlySpan<Viewport<float>> CurrentViewports => _viewports;

    public ReadOnlySpan<Rectangle<int>> CurrentScissors => _scissors;

    public NativePoint TargetOrigin { get; set; }

    public ReadOnlySpan<Type> VertexTypes => _vertexLayout == null ? default : _vertexLayout.Types;

    public Type VertexType
    {
        get => _vertexLayout == null ? null : _vertexLayout.Types[0];
        set
        {
            if (value == null)
            {
                SetVertexTypes();
            }
            else
            {
                SetVertexTypes(value);
            }
        }
    }

    public IEffectResourceLinker CreateEffectResourceLinker() => new WebGpuResourceLinker(MainDevice.Samplers);

    public IEffectPass CreateEffectPass(Logger logger, Effect effect, EffectTechnique technique, EffectData.Pass pass,
        string name) => new WebGpuEffectPass(this, effect, technique, pass, name);

    public IEffectPassShaders CreateEffectPassShaders(EffectData data, EffectData.Pass pass, string effectName,
        string techniqueName, string passName, YCbCrConversion[] conversions) =>
        new WebGpuEffectPassShaders(MainDevice, data, pass, $"{effectName}.{techniqueName}.{passName}", conversions);

    public void SetViewports(params ReadOnlySpan<Viewport<float>> viewports)
    {
        if (!viewports.IsEmpty && !viewports.SequenceEqual(_viewports))
        {
            _viewports = viewports.ToArray();
        }
    }

    public void SetScissors(params ReadOnlySpan<Rectangle<int>> scissors)
    {
        if (!scissors.IsEmpty && !scissors.SequenceEqual(_scissors))
        {
            _scissors = scissors.ToArray();
        }
    }

    public void SetVertexTypes(params ReadOnlySpan<Type> vertexTypes)
    {
        if (VertexTypes.SequenceEqual(vertexTypes))
        {
            return;
        }

        _vertexLayout = vertexTypes.IsEmpty ? null : MainDevice.KnownStates.VerticesOf(vertexTypes);
        _areBuffersDrawn = false;
    }

    public void SetVertexBuffer(IBuffer vertexBuffer) => SetVertexBuffers(vertexBuffer);

    public void SetVertexBuffers(params ReadOnlySpan<IBuffer> vertexBuffers)
    {
        if (!vertexBuffers.IsEmpty && !vertexBuffers.SequenceEqual(_vertexBuffers))
        {
            _vertexBuffers = vertexBuffers.ToArray();
            _areBuffersDrawn = false;
        }
    }

    public void SetIndexBuffer(IBuffer indexBuffer)
    {
        _isIndexBufferDrawn &= ReferenceEquals(_indexBuffer, indexBuffer);
        _indexBuffer = indexBuffer;
    }

    /// <summary>Takes the shaders of the pass applied; its groups follow, one by one.</summary>
    public void BeginPass(WebGpuEffectPassShaders shaders)
    {
        _shaders = shaders;
        if (_groups.Length != shaders.Groups.Length)
        {
            _groups = new GpuBindGroup[shaders.Groups.Length];
            _offsets = new uint[_groups.Length][];
            _drawnGroups = new GpuBindGroup[_groups.Length];
        }
    }

    /// <summary>Takes a bind group of the pass applied, its constants at <paramref name="offsets"/>.</summary>
    public void UseGroup(int index, GpuBindGroup group, uint[] offsets)
    {
        _groups[index] = group;
        if (_offsets[index] == null || !offsets.AsSpan().SequenceEqual(_offsets[index]))
        {
            if (_offsets[index]?.Length != offsets.Length)
            {
                _offsets[index] = new uint[offsets.Length];
            }

            offsets.CopyTo(_offsets[index], 0);
            _drawnGroups[index] = null;
        }
    }

    public void Draw(ulong vertexCount, uint instanceCount, uint firstVertex = 0, uint firstInstance = 0)
    {
        if (PrepareDraw())
        {
            _pass.Draw((uint)vertexCount, instanceCount, firstVertex, firstInstance);
        }
    }

    public void Draw(IBuffer vertexBuffer, uint vertexCount, uint instanceCount = 1)
    {
        SetVertexBuffer(vertexBuffer);
        Draw(vertexCount, instanceCount);
    }

    public void DrawIndexed(IBuffer vertexBuffer, IBuffer indexBuffer, uint instanceCount = 1, uint indexCount = 0)
    {
        SetVertexBuffer(vertexBuffer);
        SetIndexBuffer(indexBuffer);
        DrawIndexed(indexCount > 0 ? indexCount : (uint)indexBuffer.ElementCount, instanceCount);
    }

    public void DrawIndexed(uint indexCount, uint instanceCount = 1, uint firstIndex = 0, int vertexOffset = 0,
        uint firstInstance = 0)
    {
        if (!PrepareDraw())
        {
            return;
        }

        SetDrawnIndexBuffer();
        _pass.DrawIndexed(indexCount, instanceCount, firstIndex, vertexOffset, firstInstance);
    }

    public void DrawIndirect(IBuffer vertexBuffer, IBuffer indirectBuffer, uint drawCount = 1, uint stride = 16)
    {
        SetVertexBuffer(vertexBuffer);
        DrawIndirect(indirectBuffer, 0, drawCount, stride);
    }

    public void DrawIndirect(IBuffer indirectBuffer, ulong offset, uint drawCount, uint stride = 16)
    {
        if (!PrepareDraw())
        {
            return;
        }

        var counts = indirectBuffer.WebGpu;
        for (var i = 0u; i < drawCount; i++)
        {
            _pass.DrawIndirect(counts.Handle, counts.Offset + offset + (ulong)i * stride);
        }
    }

    public void DrawIndexedIndirect(IBuffer vertexBuffer, IBuffer indexBuffer, IBuffer indirectBuffer, ulong offset = 0)
    {
        SetVertexBuffer(vertexBuffer);
        SetIndexBuffer(indexBuffer);
        if (!PrepareDraw())
        {
            return;
        }

        SetDrawnIndexBuffer();
        var counts = indirectBuffer.WebGpu;
        _pass.DrawIndexedIndirect(counts.Handle, counts.Offset + offset);
    }

    // The index buffer given to the pass, unless it is there already.
    private void SetDrawnIndexBuffer()
    {
        if (_isIndexBufferDrawn)
        {
            return;
        }

        var indices = _indexBuffer.WebGpu;
        _pass.SetIndexBuffer(indices.Handle, GpuIndexFormat.Uint32, indices.Offset, indices.DeviceMemoryBytes);
        _isIndexBufferDrawn = true;
    }

    public void Dispatch(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1)
    {
        if (CurrentEffectPass == null || _shaders == null)
        {
            throw new InvalidOperationException("Effect pass should be applied before executing dispatch");
        }

        LeaveRenderingForTransfers();
        var pass = FrameEncoder().BeginComputePass();
        pass.SetPipeline(_shaders.TakeComputePipeline());
        for (var i = 0; i < _groups.Length; i++)
        {
            pass.SetBindGroup((uint)i, _groups[i], _offsets[i]);
        }

        pass.DispatchWorkgroups(groupCountX, groupCountY, groupCountZ);
        pass.End();
        _writesMemory = true;
    }

    /// <summary>Nothing to do: WebGPU orders the reads and writes of a buffer itself.</summary>
    public void BufferBarrier(IBuffer buffer, PipelineStages srcStage, MemoryAccess srcAccess, PipelineStages dstStage,
        MemoryAccess dstAccess)
    {
    }

    private void OpenPendingRendering()
    {
        if (_resumePending)
        {
            ResumeRendering();
        }
    }

    private void ForgetPassState()
    {
        _drawnShaders = null;
        _drawnViewport = null;
        _drawnScissor = null;
        _drawnStencilReference = null;
        _areBuffersDrawn = false;
        _isIndexBufferDrawn = false;
        Array.Clear(_drawnGroups);
    }

    private bool PrepareDraw()
    {
        if (CurrentEffectPass == null || _shaders == null)
        {
            throw new InvalidOperationException("Effect pass should be applied before executing draw");
        }

        // A card that throws every fragment away, or every face, draws nothing.
        if (RasterizerDiscardEnabled || CullMode == CullMode.FrontAndBack)
        {
            return false;
        }

        OpenPendingRendering();
        if (_pass == null)
        {
            throw new InvalidOperationException("Nothing is drawn outside a rendering.");
        }

        if (!SetClip())
        {
            return false;
        }

        var state = StateOf();
        if (!ReferenceEquals(_drawnShaders, _shaders) || state != _drawnState)
        {
            var pipeline = CanLeaveOut() ? _shaders.FindPipeline(state) : _shaders.PipelineOf(state);
            if (pipeline == null)
            {
                _leftOut = true;
                return false;
            }

            _pass.SetPipeline(pipeline);
            _drawnShaders = _shaders;
            _drawnState = state;
        }

        _hasDrawn |= _drawsOnCanvas;
        SetGroupsAndBuffers();
        if (StencilTestEnabled && _drawnStencilReference != StencilReference)
        {
            _pass.SetStencilReference(StencilReference);
            _drawnStencilReference = StencilReference;
        }

        return true;
    }

    private bool CanLeaveOut()
    {
        // The canvas alone is drawn anew each frame: what goes into a texture may be drawn once, and what is marked in
        // the stencil goes with what is drawn by it. A canvas just emptied has no frame to show in the meantime.
        return _drawsOnCanvas && !StencilTestEnabled && Presenter is WebGpuCanvasPresenter { IsEmptied: false };
    }

    private bool SetClip()
    {
        if (_viewports.Length > 0)
        {
            var viewport = _viewports[0];
            viewport.X -= TargetOrigin.X;
            viewport.Y -= TargetOrigin.Y;
            if (viewport.Width <= 0 || viewport.Height <= 0)
            {
                return false;
            }

            if (_drawnViewport != viewport)
            {
                _pass.SetViewport(viewport.X, viewport.Y, viewport.Width, viewport.Height, viewport.MinDepth,
                    viewport.MaxDepth);
                _drawnViewport = viewport;
            }
        }

        var scissor = _scissors.Length > 0
            ? ClipToPass(_scissors[0])
            : new Rectangle<int>(0, 0, (int)_passSize.Width, (int)_passSize.Height);
        if (scissor.Width == 0 || scissor.Height == 0)
        {
            return false;
        }

        if (_drawnScissor != scissor)
        {
            _pass.SetScissorRect((uint)scissor.X, (uint)scissor.Y, (uint)scissor.Width, (uint)scissor.Height);
            _drawnScissor = scissor;
        }

        return true;
    }

    private Rectangle<int> ClipToPass(Rectangle<int> area)
    {
        var left = Math.Clamp((long)area.X - TargetOrigin.X, 0, _passSize.Width);
        var top = Math.Clamp((long)area.Y - TargetOrigin.Y, 0, _passSize.Height);
        var right = Math.Clamp((long)area.X - TargetOrigin.X + area.Width, left, _passSize.Width);
        var bottom = Math.Clamp((long)area.Y - TargetOrigin.Y + area.Height, top, _passSize.Height);
        return new Rectangle<int>((int)left, (int)top, (int)(right - left), (int)(bottom - top));
    }

    private void SetGroupsAndBuffers()
    {
        for (var i = 0; i < _groups.Length; i++)
        {
            if (!ReferenceEquals(_drawnGroups[i], _groups[i]))
            {
                _pass.SetBindGroup((uint)i, _groups[i], _offsets[i]);
                _drawnGroups[i] = _groups[i];
            }
        }

        if (_areBuffersDrawn || _vertexLayout == null)
        {
            return;
        }

        for (var i = 0; i < Math.Min(_vertexBuffers.Length, _vertexLayout.Buffers.Length); i++)
        {
            var vertices = _vertexBuffers[i].WebGpu;
            _pass.SetVertexBuffer((uint)i, vertices.Handle, vertices.Offset, vertices.DeviceMemoryBytes);
        }

        _areBuffersDrawn = true;
    }

    private WebGpuPipelineState StateOf()
    {
        if (LogicOperationsEnabled)
        {
            throw new NotSupportedException("WebGPU has no logic operations.");
        }

        // As on Vulkan, a depth buffer without a stencil tests none.
        var hasDepth = _targetLayout.Depth != null;
        var hasStencil = StencilTestEnabled && _targetLayout.HasStencil;
        var hasBias = hasDepth && DepthBiasEnabled &&
                      PrimitiveTopology is PrimitiveType.TriangleList or PrimitiveType.TriangleStrip;
        return new WebGpuPipelineState(_targetLayout, _vertexLayout, PrimitiveTopology, CullMode, FrontFace,
            ColorBlendEnabled, ColorBlendEnabled ? ColorBlendEquation : default,
            ColorBlendEnabled ? MainDevice.KnownStates.BlendsOf(TargetBlendEquations) : null, ColorComponentFlags,
            hasDepth && DepthTestEnabled && DepthWriteEnable,
            hasDepth && DepthTestEnabled ? DepthCompareFunction : CompareFunction.Always,
            hasStencil ? StencilCompareOp : CompareFunction.Always,
            hasStencil ? StencilPassOp : StencilOperation.Unchanged, hasStencil ? StencilWriteMask : 0,
            SampleMask is { Length: > 0 } mask ? mask[0] : uint.MaxValue, AlphaToCoverageEnable,
            hasBias ? (int)DepthBiasConstantFactor : 0, hasBias ? DepthBiasSlopeFactor : 0,
            hasBias ? DepthBiasClamp : 0);
    }
}
