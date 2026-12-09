using System;
using System.IO;
using System.Threading.Tasks;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Pulsar;

namespace Adamantium.ECS.Audio;

/// <summary>Reads a sound whole into memory, however long - an asset file as imported, a sound file as it is: for what
/// needs every frame at hand, as an instrument's sample. A sound played as it is, is loaded as a <see cref="Sound"/>.</summary>
public sealed class SoundDataAssetReader : IAssetReader
{
    public Task<object> ReadAssetAsync(IAssetService assets, AssetReaderParameters parameters) =>
        Task.FromResult((object)Read(parameters));

    private static SoundData Read(in AssetReaderParameters parameters)
    {
        if (parameters.Data != null)
            return SoundFile.Read(parameters.Data);

        if (parameters.AssetPath.EndsWith(AssetFile.FileExtension, StringComparison.OrdinalIgnoreCase))
            return BakedSound.ReadWhole(new SoundAssetStorage(parameters.AssetPath));

        using var stream = File.OpenRead(parameters.AssetPath);
        return SoundFile.Read(stream);
    }
}
