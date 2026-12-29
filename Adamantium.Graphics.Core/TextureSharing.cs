namespace Adamantium.Graphics.Core;

/// <summary>Whether one queue family owns a texture at a time or several use it at once; values match VkSharingMode.</summary>
public enum TextureSharing
{
    Exclusive = 0,
    Concurrent = 1
}
