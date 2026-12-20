namespace Adamantium.Graphics.Core;

/// <summary>What a fragment that passes the stencil test writes to the stencil buffer; values match VkStencilOp.</summary>
public enum StencilOperation
{
    Unchanged = 0,
    Zero = 1,
    Replace = 2,
    IncrementAndClamp = 3,
    DecrementAndClamp = 4,
    Invert = 5,
    IncrementAndWrap = 6,
    DecrementAndWrap = 7
}
