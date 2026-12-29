using System;
using Adamantium.Core.Shared;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Metal.Effects;
using Adamantium.Mathematics;
using Adamantium.Metal;
using EffectTechnique = Adamantium.Graphics.Core.EffectsFramework.EffectTechnique;

namespace Adamantium.Graphics.Metal;

internal sealed partial class MetalGraphicsDevice
{
    private const uint IndexSize = sizeof(uint);
    private const uint IndirectSize = 4 * sizeof(uint);
    private const uint IndexedIndirectSize = 5 * sizeof(uint);

    private readonly MetalArguments _vertexArguments;
    private readonly MetalArguments _taskArguments;
    private readonly MetalArguments _meshArguments;
    private readonly MetalArguments _pixelArguments;
    private readonly MetalArguments _computeArguments;
    private Viewport<float>[] _viewports = [];
    private Rectangle<int>[] _scissors = [];
    private MetalVertexLayout _vertexLayout;
    private IBuffer[] _vertexBuffers = [];
    private IBuffer _indexBuffer;
    private MetalEffectPassShaders _shaders;

    private MetalEffectPassShaders _drawnShaders;
    private MetalPipelineState _drawnState;
    private MetalRasterState _drawnRaster;
    private MetalDepthState _drawnDepth;
    private Viewport<float>? _drawnViewport;
    private Rectangle<int> _drawnScissor;
    private uint? _drawnStencilReference;
    private bool _verticesWait;
    private bool _verticesAwaitPixels;
    private bool _drawingAwaitsGeometry;
    private ulong _textureTable;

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

    public IEffectResourceLinker CreateEffectResourceLinker() => new MetalResourceLinker(MainDevice.Samplers);

    public IEffectPass CreateEffectPass(Logger logger, Effect effect, EffectTechnique technique, EffectData.Pass pass,
        string name) => new MetalEffectPass(this, effect, technique, pass, name);

    public IEffectPassShaders CreateEffectPassShaders(EffectData data, EffectData.Pass pass, string effectName,
        string techniqueName, string passName, YCbCrConversion[] conversions) =>
        new MetalEffectPassShaders(MainDevice, data, pass, $"{effectName}.{techniqueName}.{passName}", conversions);

    public void SetViewports(params ReadOnlySpan<Viewport<float>> viewports)
    {
        if (!viewports.IsEmpty && !viewports.SequenceEqual(_viewports))
        {
            Refill(ref _viewports, viewports);
        }
    }

    public void SetScissors(params ReadOnlySpan<Rectangle<int>> scissors)
    {
        if (!scissors.IsEmpty && !scissors.SequenceEqual(_scissors))
        {
            Refill(ref _scissors, scissors);
        }
    }

    public void SetVertexTypes(params ReadOnlySpan<Type> vertexTypes)
    {
        if (!VertexTypes.SequenceEqual(vertexTypes))
        {
            _vertexLayout = vertexTypes.IsEmpty ? null : MainDevice.KnownStates.GetVertices(vertexTypes);
        }
    }

    public void SetVertexBuffer(IBuffer vertexBuffer) => SetVertexBuffers(vertexBuffer);

    public void SetVertexBuffers(params ReadOnlySpan<IBuffer> vertexBuffers)
    {
        if (!vertexBuffers.IsEmpty && !vertexBuffers.SequenceEqual(_vertexBuffers))
        {
            Refill(ref _vertexBuffers, vertexBuffers);
        }
    }

    public void SetIndexBuffer(IBuffer indexBuffer) => _indexBuffer = indexBuffer;

    /// <summary>Takes the shaders of the pass applied; what they are given goes into the arguments of each stage.</summary>
    public void UseShaders(MetalEffectPassShaders shaders) => _shaders = shaders;

    /// <summary>What the shader of <paramref name="stage"/> is given.</summary>
    public MetalArguments GetArguments(EffectStage stage) => stage switch
    {
        EffectStage.Vertex => _vertexArguments,
        EffectStage.Task => _taskArguments,
        EffectStage.Mesh => _meshArguments,
        EffectStage.Pixel => _pixelArguments,
        _ => _computeArguments
    };

    public void Draw(ulong vertexCount, uint instanceCount, uint firstVertex = 0, uint firstInstance = 0)
    {
        if (vertexCount > 0 && instanceCount > 0 && PrepareDraw())
        {
            _pass.DrawPrimitives(GetPrimitive(), firstVertex, vertexCount, instanceCount, firstInstance);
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
        if (indexCount == 0 || instanceCount == 0 || !PrepareDraw())
        {
            return;
        }

        var indices = _indexBuffer.Metal.Memory;
        var offset = (ulong)firstIndex * IndexSize;
        _pass.DrawIndexedPrimitives(GetPrimitive(), indexCount, IndexType.UInt32, indices.Address + offset,
            indices.Size - offset, instanceCount, vertexOffset, firstInstance);
    }

    public void DrawIndirect(IBuffer vertexBuffer, IBuffer indirectBuffer, uint drawCount = 1, uint stride = 16)
    {
        SetVertexBuffer(vertexBuffer);
        DrawIndirect(indirectBuffer, 0, drawCount, stride);
    }

    public void DrawIndirect(IBuffer indirectBuffer, ulong offset, uint drawCount, uint stride = 16)
    {
        if (drawCount == 0)
        {
            return;
        }

        CheckIndirect(indirectBuffer, offset, drawCount, stride);
        if (!PrepareDraw())
        {
            return;
        }

        var counts = indirectBuffer.Metal.Memory.Address + offset;
        for (var i = 0u; i < drawCount; i++)
        {
            _pass.DrawPrimitives(GetPrimitive(), counts + (ulong)i * stride);
        }
    }

    public void DrawIndexedIndirect(IBuffer vertexBuffer, IBuffer indexBuffer, IBuffer indirectBuffer, ulong offset = 0)
    {
        CheckIndirect(indirectBuffer, offset, 1, IndexedIndirectSize, IndexedIndirectSize);
        SetVertexBuffer(vertexBuffer);
        SetIndexBuffer(indexBuffer);
        if (!PrepareDraw())
        {
            return;
        }

        var indices = _indexBuffer.Metal.Memory;
        _pass.DrawIndexedPrimitives(GetPrimitive(), IndexType.UInt32, indices.Address, indices.Size,
            indirectBuffer.Metal.Memory.Address + offset);
    }

    public void DrawMeshTasks(uint groupCountX, uint groupCountY = 1, uint groupCountZ = 1)
    {
        CheckPassApplied();
        if (!_shaders.IsMeshPass)
        {
            throw new InvalidOperationException(
                $"{CurrentEffectPass.Name} has no mesh shader to launch tasks of; it is drawn by vertices.");
        }

        var count = (UInt128)groupCountX * groupCountY * groupCountZ;
        if (count == 0 || !SetDrawingState())
        {
            return;
        }

        // Metal names no limit for task shaders, only for the mesh shaders one of them, or the draw, launches.
        if (!_shaders.HasTaskShader && count > _shaders.MostMeshGroups)
        {
            throw new ArgumentOutOfRangeException(nameof(groupCountX),
                $"{groupCountX}x{groupCountY}x{groupCountZ} mesh workgroups are more than this device launches: " +
                $"at most {_shaders.MostMeshGroups} in all.");
        }

        _pass.DrawMeshThreadgroups(new MetalSize { Width = groupCountX, Height = groupCountY, Depth = groupCountZ },
            _shaders.TaskGroupSize, _shaders.MeshGroupSize);
    }

    /// <summary>Refuses what would read past the buffer: Metal does so with no word of it.</summary>
    private static void CheckIndirect(IBuffer commands, ulong offset, uint drawCount, uint stride,
        uint size = IndirectSize)
    {
        if (offset % 4 != 0)
        {
            throw new ArgumentException($"An indirect offset of {offset} is not a multiple of 4.", nameof(offset));
        }

        if (drawCount > 1 && (stride < size || stride % 4 != 0))
        {
            throw new ArgumentException($"A stride of {stride} holds no command of {size} bytes on a 4-byte boundary.",
                nameof(stride));
        }

        if (offset + (drawCount - 1) * (ulong)stride + size > commands.TotalSize)
        {
            throw new ArgumentException(
                $"{drawCount} commands from {offset} reach past the buffer's {commands.TotalSize} bytes.",
                nameof(drawCount));
        }
    }

    /// <summary>Copies into the same array where it fits: draws change these too often for a new one each time.</summary>
    private static void Refill<T>(ref T[] target, ReadOnlySpan<T> values)
    {
        if (target.Length != values.Length)
        {
            target = new T[values.Length];
        }

        values.CopyTo(target);
    }

    private void OpenPendingRendering()
    {
        if (_resumePending)
        {
            ResumeRendering();
        }
    }

    /// <summary>Takes the state Metal begins a rendering with for the one drawn in; Metal warns of setting it again.
    /// </summary>
    private void BeginPassState()
    {
        _drawnShaders = null;
        _drawnRaster = MetalRasterState.Initial;
        _drawnDepth = MetalDepthState.None;
        _drawnViewport = null;
        _drawnScissor = new Rectangle<int>(0, 0, (int)_passSize.Width, (int)_passSize.Height);
        _drawnStencilReference = null;
    }

    /// <summary>Makes ready to draw vertices; false where nothing would be seen.</summary>
    private bool PrepareDraw()
    {
        CheckPassApplied();
        if (_shaders.IsMeshPass)
        {
            throw new InvalidOperationException(
                $"{CurrentEffectPass.Name} is a mesh pass, drawn by {nameof(DrawMeshTasks)}, not by vertices.");
        }

        if (!SetDrawingState())
        {
            return false;
        }

        if (_vertexLayout != null)
        {
            for (var i = 0; i < Math.Min(_vertexBuffers.Length, _vertexLayout.Types.Length); i++)
            {
                _vertexArguments.SetBuffer(MetalVertexLayout.GetBufferIndex(i), _vertexBuffers[i].Metal.Memory.Address);
            }
        }

        return true;
    }

    private void CheckPassApplied()
    {
        if (CurrentEffectPass == null || _shaders == null)
        {
            throw new InvalidOperationException("Effect pass should be applied before executing draw");
        }
    }

    /// <summary>Sets what the state changed since the last draw; false where nothing would be seen.</summary>
    private bool SetDrawingState()
    {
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

        var state = GetPipelineState();
        if (!ReferenceEquals(_drawnShaders, _shaders) || state != _drawnState)
        {
            _pass.SetRenderPipelineState(_shaders.GetPipeline(state));
            _drawnShaders = _shaders;
            _drawnState = state;
        }

        SetDynamicState();
        FollowTextureTable();
        if (_shaders.ReadsTexturesInVertices)
        {
            HaveVerticesWait();
        }

        return true;
    }

    /// <summary>Gives the shaders the texture table where it is now: it may have grown since the pass was applied.</summary>
    private void FollowTextureTable()
    {
        var address = MainDevice.TextureTable.Address;
        if (address == _textureTable)
        {
            return;
        }

        _textureTable = address;
        foreach (var stage in _shaders.Stages)
        {
            foreach (var binding in stage.Bindings)
            {
                if (binding.IsTextureTable)
                {
                    GetArguments(stage.Stage).SetBuffer(binding.Index, address);
                }
            }
        }
    }

    /// <summary>Has the vertices of this rendering wait for the pixels of those before; most read none, and do not.</summary>
    private void HaveVerticesWait()
    {
        if (!_verticesWait)
        {
            _pass.BarrierAfterQueueStages(Stages.Fragment, MetalCommands.Geometry, MetalCommands.Seen);
            _verticesWait = true;
        }
    }

    private void SetDynamicState()
    {
        var hasBias = DepthBiasEnabled && GetTopology() == PrimitiveTopologyClass.Triangle;
        var raster = new MetalRasterState(CullMode, FrontFace, PolygonMode, DepthClampEnable,
            hasBias ? DepthBiasConstantFactor : 0, hasBias ? DepthBiasSlopeFactor : 0, hasBias ? DepthBiasClamp : 0);
        SetRaster(raster);

        // As on Vulkan, a depth buffer without a stencil tests none.
        var testsDepth = _depth != null && DepthTestEnabled;
        var testsStencil = StencilTestEnabled && _depth != null && _depth.SurfaceFormat.HasStencilFormat();
        var depth = MetalDepthState.None;
        if (testsDepth)
        {
            depth = depth with { DepthWrite = DepthWriteEnable, DepthCompare = DepthCompareFunction };
        }

        if (testsStencil)
        {
            depth = depth with
            {
                StencilCompare = StencilCompareOp, StencilPass = StencilPassOp, StencilWriteMask = StencilWriteMask
            };
        }

        SetDepth(depth);
        if (testsStencil && _drawnStencilReference != StencilReference)
        {
            _pass.SetStencilReferenceValue(StencilReference);
            _drawnStencilReference = StencilReference;
        }
    }

    private void SetRaster(in MetalRasterState raster)
    {
        if (_drawnRaster != raster)
        {
            raster.Set(_pass, _drawnRaster);
            _drawnRaster = raster;
        }
    }

    private void SetDepth(in MetalDepthState depth)
    {
        if (_drawnDepth != depth)
        {
            _pass.SetDepthStencilState(MainDevice.KnownStates.GetDepth(depth));
            _drawnDepth = depth;
        }
    }

    private void SetScissor(in Rectangle<int> scissor)
    {
        if (_drawnScissor != scissor)
        {
            _pass.SetScissorRect(new ScissorRect
            {
                X = (ulong)scissor.X, Y = (ulong)scissor.Y, Width = (ulong)scissor.Width, Height = (ulong)scissor.Height
            });
            _drawnScissor = scissor;
        }
    }

    private bool SetClip()
    {
        var viewport = new Viewport<float>(0, 0, _passSize.Width, _passSize.Height, 0, 1);
        if (_viewports.Length > 0)
        {
            viewport = _viewports[0];
            viewport.X -= TargetOrigin.X;
            viewport.Y -= TargetOrigin.Y;
        }

        if (viewport.Width <= 0 || viewport.Height <= 0)
        {
            return false;
        }

        if (_drawnViewport != viewport)
        {
            // Shaders have Y down, as Vulkan's clip space has, and Metal's has it up: so, from the bottom upward.
            _pass.SetViewport(new Adamantium.Metal.Viewport
            {
                OriginX = viewport.X, OriginY = viewport.Y + viewport.Height, Width = viewport.Width,
                Height = -viewport.Height, Znear = viewport.MinDepth, Zfar = viewport.MaxDepth
            });
            _drawnViewport = viewport;
        }

        var scissor = _scissors.Length > 0
            ? ClipToPass(_scissors[0])
            : new Rectangle<int>(0, 0, (int)_passSize.Width, (int)_passSize.Height);
        if (scissor.Width == 0 || scissor.Height == 0)
        {
            return false;
        }

        SetScissor(scissor);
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

    private MetalPrimitiveType GetPrimitive() => PrimitiveTopology switch
    {
        PrimitiveType.PointList => MetalPrimitiveType.Point,
        PrimitiveType.LineList => MetalPrimitiveType.Line,
        PrimitiveType.LineStrip => MetalPrimitiveType.LineStrip,
        PrimitiveType.TriangleList => MetalPrimitiveType.Triangle,
        PrimitiveType.TriangleStrip => MetalPrimitiveType.TriangleStrip,
        _ => throw new NotSupportedException($"Metal draws no {PrimitiveTopology}.")
    };

    /// <summary>What is drawn, by the topology set; by its shader of a mesh pass, which takes no topology.</summary>
    private PrimitiveTopologyClass GetTopology()
    {
        if (_shaders.IsMeshPass)
        {
            return _shaders.MeshesAreTriangles ? PrimitiveTopologyClass.Triangle : PrimitiveTopologyClass.Unspecified;
        }

        return GetPrimitive() switch
        {
            MetalPrimitiveType.Point => PrimitiveTopologyClass.Point,
            MetalPrimitiveType.Line or MetalPrimitiveType.LineStrip => PrimitiveTopologyClass.Line,
            _ => PrimitiveTopologyClass.Triangle
        };
    }

    private MetalPipelineState GetPipelineState()
    {
        if (LogicOperationsEnabled)
        {
            throw new NotSupportedException("Metal has no logic operations.");
        }

        var vertices = _shaders.IsMeshPass ? null : _vertexLayout;
        return new MetalPipelineState(_targetLayout, vertices, GetTopology(), ColorBlendEnabled,
            ColorBlendEnabled ? ColorBlendEquation : default,
            ColorBlendEnabled ? MainDevice.KnownStates.GetBlends(TargetBlendEquations) : null, ColorComponentFlags,
            AlphaToCoverageEnable);
    }
}
