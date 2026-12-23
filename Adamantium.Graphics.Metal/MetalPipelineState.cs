using System;
using Adamantium.Graphics.Core;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>The drawing state Metal holds fixed in a pipeline; equal states draw with the same one.</summary>
internal readonly record struct MetalPipelineState(
    MetalTargetLayout Targets,
    MetalVertexLayout Vertices,
    PrimitiveTopologyClass Topology,
    bool BlendEnabled,
    BlendEquation Blend,
    BlendEquation[] TargetBlends,
    ColorWriteMask WriteMask,
    bool AlphaToCoverage)
{
    /// <summary>Describes this state for a pipeline whose pixel shader writes <paramref name="outputs"/> colors.</summary>
    public void Describe(RenderPipelineDescriptor descriptor, int outputs)
    {
        if (Vertices != null)
        {
            Vertices.Describe(descriptor.VertexDescriptor);
        }

        descriptor.InputPrimitiveTopology = Topology;
        descriptor.RasterSampleCount = Targets.Samples;
        descriptor.AlphaToCoverageState = GetAlphaToCoverage();
        DescribeColors(descriptor.ColorAttachments, outputs);
    }

    /// <summary>Describes this state for a pipeline of mesh shaders whose pixel shader writes
    /// <paramref name="outputs"/> colors.</summary>
    public void Describe(MeshRenderPipelineDescriptor descriptor, int outputs)
    {
        descriptor.RasterSampleCount = Targets.Samples;
        descriptor.AlphaToCoverageState = GetAlphaToCoverage();
        DescribeColors(descriptor.ColorAttachments, outputs);
    }

    private AlphaToCoverageState GetAlphaToCoverage() => AlphaToCoverage && Targets.Samples > 1
        ? AlphaToCoverageState.Enabled
        : AlphaToCoverageState.Disabled;

    private void DescribeColors(RenderPipelineColorAttachmentDescriptorArray attachments, int outputs)
    {
        for (var i = 0; i < Targets.Colors.Length; i++)
        {
            var attachment = attachments[(ulong)i];
            attachment.PixelFormat = Targets.Colors[i];
            attachment.WriteMask = i < outputs ? MaskOf(WriteMask) : MetalColorWriteMask.None;
            if (BlendEnabled && i < outputs)
            {
                Describe(TargetBlends != null && i < TargetBlends.Length ? TargetBlends[i] : Blend, attachment);
            }
        }
    }

    private static void Describe(BlendEquation blend, RenderPipelineColorAttachmentDescriptor attachment)
    {
        attachment.BlendingState = BlendState.Enabled;
        attachment.SourceRGBBlendFactor = FactorOf(blend.SourceColor);
        attachment.DestinationRGBBlendFactor = FactorOf(blend.DestinationColor);
        attachment.RgbBlendOperation = (BlendOperation)blend.ColorOperation;
        attachment.SourceAlphaBlendFactor = FactorOf(blend.SourceAlpha);
        attachment.DestinationAlphaBlendFactor = FactorOf(blend.DestinationAlpha);
        attachment.AlphaBlendOperation = (BlendOperation)blend.AlphaOperation;
    }

    private static MetalColorWriteMask MaskOf(ColorWriteMask mask) =>
        (mask.HasFlag(ColorWriteMask.Red) ? MetalColorWriteMask.Red : MetalColorWriteMask.None) |
        (mask.HasFlag(ColorWriteMask.Green) ? MetalColorWriteMask.Green : MetalColorWriteMask.None) |
        (mask.HasFlag(ColorWriteMask.Blue) ? MetalColorWriteMask.Blue : MetalColorWriteMask.None) |
        (mask.HasFlag(ColorWriteMask.Alpha) ? MetalColorWriteMask.Alpha : MetalColorWriteMask.None);

    private static BlendFactor FactorOf(BlendingFactor factor) => factor switch
    {
        BlendingFactor.Zero => BlendFactor.Zero,
        BlendingFactor.One => BlendFactor.One,
        BlendingFactor.SourceColor => BlendFactor.SourceColor,
        BlendingFactor.OneMinusSourceColor => BlendFactor.OneMinusSourceColor,
        BlendingFactor.DestinationColor => BlendFactor.DestinationColor,
        BlendingFactor.OneMinusDestinationColor => BlendFactor.OneMinusDestinationColor,
        BlendingFactor.SourceAlpha => BlendFactor.SourceAlpha,
        BlendingFactor.OneMinusSourceAlpha => BlendFactor.OneMinusSourceAlpha,
        BlendingFactor.DestinationAlpha => BlendFactor.DestinationAlpha,
        BlendingFactor.OneMinusDestinationAlpha => BlendFactor.OneMinusDestinationAlpha,
        BlendingFactor.ConstantColor => BlendFactor.BlendColor,
        BlendingFactor.OneMinusConstantColor => BlendFactor.OneMinusBlendColor,
        BlendingFactor.ConstantAlpha => BlendFactor.BlendAlpha,
        BlendingFactor.OneMinusConstantAlpha => BlendFactor.OneMinusBlendAlpha,
        BlendingFactor.SourceAlphaSaturate => BlendFactor.SourceAlphaSaturated,
        BlendingFactor.SecondSourceColor => BlendFactor.Source1Color,
        BlendingFactor.OneMinusSecondSourceColor => BlendFactor.OneMinusSource1Color,
        BlendingFactor.SecondSourceAlpha => BlendFactor.Source1Alpha,
        BlendingFactor.OneMinusSecondSourceAlpha => BlendFactor.OneMinusSource1Alpha,
        _ => throw new NotSupportedException($"The Metal back end blends with no {factor}.")
    };
}
