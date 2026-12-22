using Adamantium.Graphics.Core;
using Adamantium.Metal;

namespace Adamantium.Graphics.Metal;

/// <summary>How draws test and write depth and stencil; equal ones share one object of Metal's.</summary>
internal readonly record struct MetalDepthState(
    bool DepthWrite,
    CompareFunction DepthCompare,
    CompareFunction StencilCompare,
    StencilOperation StencilPass,
    uint StencilWriteMask)
{
    public static MetalDepthState None { get; } =
        new(false, CompareFunction.Always, CompareFunction.Always, StencilOperation.Unchanged, 0);

    /// <summary>The object of Metal's for this state.</summary>
    public DepthStencilState Create(Device device)
    {
        using var stencil = new StencilDescriptor
        {
            StencilCompareFunction = (MetalCompareFunction)StencilCompare,
            DepthStencilPassOperation = (MetalStencilOperation)StencilPass,
            ReadMask = 0xFF,
            WriteMask = StencilWriteMask
        };
        using var descriptor = new DepthStencilDescriptor
        {
            IsDepthWriteEnabled = DepthWrite,
            DepthCompareFunction = (MetalCompareFunction)DepthCompare,
            FrontFaceStencil = stencil,
            BackFaceStencil = stencil
        };
        return device.NewDepthStencilState(descriptor);
    }
}
