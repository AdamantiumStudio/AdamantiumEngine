namespace Adamantium.Graphics.Core;

/// <summary>How a depth or stencil test compares a fragment's value with the stored one; values match VkCompareOp.</summary>
public enum CompareFunction
{
    Never = 0,
    Less = 1,
    Equal = 2,
    LessOrEqual = 3,
    Greater = 4,
    NotEqual = 5,
    GreaterOrEqual = 6,
    Always = 7
}
