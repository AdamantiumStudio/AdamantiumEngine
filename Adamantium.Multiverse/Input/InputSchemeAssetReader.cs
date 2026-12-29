using Adamantium.Graphics.Core.Assets;

namespace Adamantium.Multiverse.Input;

/// <summary>Reads a control scheme (<see cref="InputScheme"/>, <c>.acontrols</c>) as an asset.</summary>
public sealed class InputSchemeAssetReader : IAssetReader
{
    public Task<object> ReadAssetAsync(IAssetService assets, AssetReaderParameters parameters)
    {
        using Stream stream = parameters.Data != null
            ? new MemoryStream(parameters.Data, false)
            : File.OpenRead(parameters.AssetPath);
        return Task.FromResult((object)InputScheme.Read(stream));
    }
}
