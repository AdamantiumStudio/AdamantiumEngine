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
    public void Set(RenderCommandEncoder rendering)
    {
        rendering.SetCullMode(CullMode == CullMode.Front ? MetalCullMode.Front
            : CullMode == CullMode.Back ? MetalCullMode.Back : MetalCullMode.None);
        rendering.SetFrontFacingWinding(FrontFace == WindingOrder.Clockwise
            ? Winding.Clockwise
            : Winding.CounterClockwise);
        rendering.SetTriangleFillMode(FillMode == FillMode.Solid ? TriangleFillMode.Fill : TriangleFillMode.Lines);
        rendering.SetDepthClipMode(ClampsDepth ? DepthClipMode.Clamp : DepthClipMode.Clip);
        rendering.SetDepthBias(DepthBias, DepthBiasSlope, DepthBiasClamp);
    }
}
