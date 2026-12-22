using System;
using System.Runtime.Versioning;
using Adamantium.Graphics.Core;
using Adamantium.WebGpu;

namespace Adamantium.Graphics.WebGpu;

/// <summary>The drawing state WebGPU holds fixed in a pipeline; equal states draw with the same one.</summary>
[SupportedOSPlatform("browser")]
internal readonly record struct WebGpuPipelineState(
    WebGpuTargetLayout Targets,
    WebGpuVertexLayout Vertices,
    PrimitiveType Topology,
    CullMode CullMode,
    WindingOrder FrontFace,
    bool BlendEnabled,
    BlendEquation Blend,
    BlendEquation[] TargetBlends,
    ColorWriteMask WriteMask,
    bool DepthWrite,
    CompareFunction DepthCompare,
    CompareFunction StencilCompare,
    StencilOperation StencilPass,
    uint StencilWriteMask,
    uint SampleMask,
    bool AlphaToCoverage,
    int DepthBias,
    float DepthBiasSlope,
    float DepthBiasClamp)
{
    /// <summary>The state in which triangles are drawn over <paramref name="targets"/> as they are, tested by nothing.
    /// </summary>
    public static WebGpuPipelineState Plain(WebGpuTargetLayout targets) => new(targets, null,
        PrimitiveType.TriangleList, CullMode.None, WindingOrder.Clockwise, false, default, null,
        ColorWriteMask.All, false, CompareFunction.Always, CompareFunction.Always, StencilOperation.Unchanged,
        0, uint.MaxValue, false, 0, 0, 0);

    /// <summary>Whether it draws as <paramref name="other"/>; a record's own Equals leaves garbage at each draw in a
    /// browser.</summary>
    public bool Matches(in WebGpuPipelineState other) =>
        ReferenceEquals(Targets, other.Targets) && ReferenceEquals(Vertices, other.Vertices) &&
        ReferenceEquals(TargetBlends, other.TargetBlends) && Topology == other.Topology && CullMode == other.CullMode &&
        FrontFace == other.FrontFace && BlendEnabled == other.BlendEnabled && Blend.Equals(other.Blend) &&
        WriteMask == other.WriteMask && DepthWrite == other.DepthWrite && DepthCompare == other.DepthCompare &&
        StencilCompare == other.StencilCompare && StencilPass == other.StencilPass &&
        StencilWriteMask == other.StencilWriteMask && SampleMask == other.SampleMask &&
        AlphaToCoverage == other.AlphaToCoverage && DepthBias == other.DepthBias &&
        DepthBiasSlope.Equals(other.DepthBiasSlope) && DepthBiasClamp.Equals(other.DepthBiasClamp);

    /// <summary>The pipeline of this state with these shaders.</summary>
    public GpuRenderPipelineDescriptor ToDescriptor(string name, GpuPipelineLayout layout, GpuShaderModule vertex,
        GpuShaderModule pixel, int outputs) => new()
    {
        Label = name,
        Layout = layout,
        Vertex = new GpuVertexState { Module = vertex, Buffers = Vertices?.Buffers },
        Primitive = new GpuPrimitiveState
        {
            Topology = TopologyOf(Topology),
            StripIndexFormat = Topology is PrimitiveType.LineStrip or PrimitiveType.TriangleStrip
                ? GpuIndexFormat.Uint32
                : null,
            CullMode = CullMode == CullMode.Front ? GpuCullMode.Front
                : CullMode == CullMode.Back ? GpuCullMode.Back : GpuCullMode.None,
            FrontFace = FrontFace == WindingOrder.Clockwise ? GpuFrontFace.Cw : GpuFrontFace.Ccw
        },
        DepthStencil = DepthStencilOf(),
        Multisample = new GpuMultisampleState
        {
            Count = Targets.Samples, Mask = SampleMask, AlphaToCoverageEnabled = AlphaToCoverage && Targets.Samples > 1
        },
        Fragment = new GpuFragmentState { Module = pixel, Targets = ColorsOf(outputs) }
    };

    private static GpuPrimitiveTopology TopologyOf(PrimitiveType topology) => topology switch
    {
        PrimitiveType.PointList => GpuPrimitiveTopology.PointList,
        PrimitiveType.LineList => GpuPrimitiveTopology.LineList,
        PrimitiveType.LineStrip => GpuPrimitiveTopology.LineStrip,
        PrimitiveType.TriangleList => GpuPrimitiveTopology.TriangleList,
        PrimitiveType.TriangleStrip => GpuPrimitiveTopology.TriangleStrip,
        _ => throw new NotSupportedException($"WebGPU draws no {topology}.")
    };

    private static GpuBlendState BlendOf(BlendEquation blend) => new()
    {
        Color = ComponentOf(blend.SourceColor, blend.DestinationColor, blend.ColorOperation),
        Alpha = ComponentOf(blend.SourceAlpha, blend.DestinationAlpha, blend.AlphaOperation)
    };

    private static GpuBlendComponent ComponentOf(BlendingFactor source, BlendingFactor destination,
        BlendingOperation operation)
    {
        // The smaller or larger of two colors takes no factors, and WebGPU wants that said.
        var hasFactors = operation is not (BlendingOperation.Min or BlendingOperation.Max);
        return new GpuBlendComponent
        {
            Operation = (GpuBlendOperation)operation,
            SrcFactor = hasFactors ? FactorOf(source) : GpuBlendFactor.One,
            DstFactor = hasFactors ? FactorOf(destination) : GpuBlendFactor.One
        };
    }

    private static GpuBlendFactor FactorOf(BlendingFactor factor) => factor switch
    {
        BlendingFactor.Zero => GpuBlendFactor.Zero,
        BlendingFactor.One => GpuBlendFactor.One,
        BlendingFactor.SourceColor => GpuBlendFactor.Src,
        BlendingFactor.OneMinusSourceColor => GpuBlendFactor.OneMinusSrc,
        BlendingFactor.DestinationColor => GpuBlendFactor.Dst,
        BlendingFactor.OneMinusDestinationColor => GpuBlendFactor.OneMinusDst,
        BlendingFactor.SourceAlpha => GpuBlendFactor.SrcAlpha,
        BlendingFactor.OneMinusSourceAlpha => GpuBlendFactor.OneMinusSrcAlpha,
        BlendingFactor.DestinationAlpha => GpuBlendFactor.DstAlpha,
        BlendingFactor.OneMinusDestinationAlpha => GpuBlendFactor.OneMinusDstAlpha,
        BlendingFactor.ConstantColor or BlendingFactor.ConstantAlpha => GpuBlendFactor.Constant,
        BlendingFactor.OneMinusConstantColor or BlendingFactor.OneMinusConstantAlpha => GpuBlendFactor.OneMinusConstant,
        BlendingFactor.SourceAlphaSaturate => GpuBlendFactor.SrcAlphaSaturated,
        _ => throw new NotSupportedException($"The WebGPU back end blends with no {factor}.")
    };

    private static GpuStencilOperation OperationOf(StencilOperation operation) => operation switch
    {
        StencilOperation.Zero => GpuStencilOperation.Zero,
        StencilOperation.Replace => GpuStencilOperation.Replace,
        StencilOperation.IncrementAndClamp => GpuStencilOperation.IncrementClamp,
        StencilOperation.DecrementAndClamp => GpuStencilOperation.DecrementClamp,
        StencilOperation.Invert => GpuStencilOperation.Invert,
        StencilOperation.IncrementAndWrap => GpuStencilOperation.IncrementWrap,
        StencilOperation.DecrementAndWrap => GpuStencilOperation.DecrementWrap,
        _ => default
    };

    private GpuColorTargetState[] ColorsOf(int outputs)
    {
        var states = new GpuColorTargetState[Targets.Colors.Length];
        for (var i = 0; i < states.Length; i++)
        {
            if (i >= outputs)
            {
                states[i] = new GpuColorTargetState { Format = Targets.Colors[i], WriteMask = GpuColorWrite.None };
                continue;
            }

            var blend = TargetBlends != null && i < TargetBlends.Length ? TargetBlends[i] : Blend;
            states[i] = new GpuColorTargetState
            {
                Format = Targets.Colors[i], Blend = BlendEnabled ? BlendOf(blend) : null,
                WriteMask = (GpuColorWrite)WriteMask
            };
        }

        return states;
    }

    private GpuDepthStencilState DepthStencilOf()
    {
        if (Targets.Depth is not { } format)
        {
            return null;
        }

        var face = new GpuStencilFaceState
        {
            Compare = (GpuCompareFunction)StencilCompare, PassOp = OperationOf(StencilPass)
        };
        return new GpuDepthStencilState
        {
            Format = format, DepthWriteEnabled = DepthWrite, DepthCompare = (GpuCompareFunction)DepthCompare,
            StencilFront = face, StencilBack = face, StencilReadMask = 0xFF, StencilWriteMask = StencilWriteMask,
            DepthBias = DepthBias, DepthBiasSlopeScale = DepthBiasSlope, DepthBiasClamp = DepthBiasClamp
        };
    }
}
