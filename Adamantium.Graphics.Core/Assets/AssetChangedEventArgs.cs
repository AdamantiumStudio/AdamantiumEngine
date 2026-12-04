using System;

namespace Adamantium.Graphics.Core.Assets;

/// <summary>An asset whose file changed on disk (<see cref="IAssetService.AssetChanged"/>): its type and name, as it
/// was loaded, and the file. The service has let go of the copy it kept; the next load reads the file again.</summary>
public sealed class AssetChangedEventArgs : EventArgs
{
    public AssetChangedEventArgs(Type assetType, string assetName, string assetPath)
    {
        AssetType = assetType;
        AssetName = assetName;
        AssetPath = assetPath;
    }

    /// <summary>The type the asset was loaded as.</summary>
    public Type AssetType { get; }

    /// <summary>The name it was loaded by.</summary>
    public string AssetName { get; }

    /// <summary>The full path of the file that changed.</summary>
    public string AssetPath { get; }
}
