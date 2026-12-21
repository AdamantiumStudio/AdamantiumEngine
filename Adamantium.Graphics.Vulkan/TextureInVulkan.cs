using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Vulkan;

/// <summary>The Vulkan objects of a texture this backend made.</summary>
internal static class TextureInVulkan
{
    extension(ITexture texture)
    {
        public VulkanTextureImplementation Vulkan => (VulkanTextureImplementation)texture.Implementation;

        public ImageViewCreateInfo Info => texture.Vulkan?.Info;

        /// <summary>The texture's Vulkan image.</summary>
        public Image GetImage() => texture.Vulkan?.Image;

        /// <summary>The view of the whole texture.</summary>
        public ImageView GetImageView() => texture.Vulkan?.View;

        /// <summary>A view of one mip level and every layer of it, made on first use and kept with the texture.</summary>
        public ImageView GetLevelView(uint level) => texture.Vulkan.GetLevelView(level);

        /// <summary>The create-info of <see cref="GetLevelView"/>'s view.</summary>
        public ImageViewCreateInfo GetLevelViewInfo(uint level) => texture.Vulkan.GetLevelViewInfo(level);
    }
}
