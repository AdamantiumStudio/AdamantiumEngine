using System;

namespace Adamantium.Graphics.Core;

/// <summary>Which faces of a triangle are not drawn; values match VkCullModeFlagBits.</summary>
[Flags]
public enum CullMode : uint
{
    None = 0,
    Front = 1,
    Back = 2,
    FrontAndBack = 3
}
