using Adamantium.Graphics.Core;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>Which faces are drawn, how, and at what depth; set for the draws that follow, not held in a pipeline.</summary>
internal readonly record struct MetalRasterState(
    CullMode CullMode,
    WindingOrder FrontFace,
    FillMode FillMode,
    bool ClampsDepth,
    float DepthBias,
    float DepthBiasSlope,
    float DepthBiasClamp)
{
    /// <summary>What Metal begins every rendering with.</summary>
    public static MetalRasterState Initial { get; } =
        new(CullMode.None, WindingOrder.Clockwise, FillMode.Solid, false, 0, 0, 0);

    /// <summary>Sets what differs from <paramref name="current"/>, the state the rendering is in.</summary>
    public void Set(RenderCommandEncoder rendering, in MetalRasterState current)
    {
        if (CullMode != current.CullMode)
        {
            rendering.SetCullMode(CullMode == CullMode.Front ? MetalCullMode.Front
                : CullMode == CullMode.Back ? MetalCullMode.Back : MetalCullMode.None);
        }

        if (FrontFace != current.FrontFace)
        {
            rendering.SetFrontFacingWinding(FrontFace == WindingOrder.Clockwise
                ? Winding.Clockwise
                : Winding.CounterClockwise);
        }

        if (FillMode != current.FillMode)
        {
            rendering.SetTriangleFillMode(FillMode == FillMode.Solid ? TriangleFillMode.Fill : TriangleFillMode.Lines);
        }

        if (ClampsDepth != current.ClampsDepth)
        {
            rendering.SetDepthClipMode(ClampsDepth ? DepthClipMode.Clamp : DepthClipMode.Clip);
        }

        if (DepthBias != current.DepthBias || DepthBiasSlope != current.DepthBiasSlope ||
            DepthBiasClamp != current.DepthBiasClamp)
        {
            rendering.SetDepthBias(DepthBias, DepthBiasSlope, DepthBiasClamp);
        }
    }
}
