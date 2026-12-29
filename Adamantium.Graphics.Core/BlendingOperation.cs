namespace Adamantium.Graphics.Core;

/// <summary>How a blend combines the weighted source and destination; values match VkBlendOp.</summary>
public enum BlendingOperation
{
    Add = 0,
    Subtract = 1,
    ReverseSubtract = 2,
    Min = 3,
    Max = 4
}
