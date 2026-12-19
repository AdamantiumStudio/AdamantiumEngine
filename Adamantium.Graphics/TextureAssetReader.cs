using System.IO;
using System.Threading.Tasks;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Assets;

namespace Adamantium.Graphics;

/// <summary>Loads a picture as a sampleable <see cref="Texture"/> on the shared resource-loader device, as its
/// <see cref="TextureLoadOptions"/> say - by default linear, with its mip levels made on the GPU.</summary>
public class TextureAssetReader : IAssetReader
{
    public Task<object> ReadAssetAsync(IAssetService assets, AssetReaderParameters parameters)
    {
        var device = (VulkanGraphicsDevice)assets.Satellites.Get<IGraphicsDeviceService>().ResourceLoaderDevice;
        var options = parameters.Options as TextureLoadOptions ?? new TextureLoadOptions();
        if (parameters.Data != null)
        {
            using var stream = new MemoryStream(parameters.Data, false);
            return Task.FromResult((object)Texture.Load(device, stream, options));
        }

        return Task.FromResult((object)Texture.Load(device, parameters.AssetPath, options));
    }
}
