using System;

namespace Adamantium.Graphics.Core;

/// <summary>Which parts of a texture a view or an operation reaches; values match VkImageAspectFlagBits.</summary>
[Flags]
public enum TextureAspects : uint
{
    None = 0,
    Color = 1,
    Depth = 2,
    Stencil = 4,
    Plane0 = 16,
    Plane1 = 32,
    Plane2 = 64
}
