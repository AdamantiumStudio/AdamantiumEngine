namespace Adamantium.Graphics.Core.Assets;

/// <summary>How <see cref="IAssetService.Load{T}"/> takes an asset.</summary>
public class AssetLoadOptions
{
    /// <summary>Off, the asset is kept and every load of it gives the same object until it is unloaded or disposed;
    /// on - as with no options at all - each load reads it anew.</summary>
    public bool AllowDuplication { get; set; }

    /// <summary>The name is the asset's path as it is, not taken from the service's root directory.</summary>
    public bool IgnoreRootDirectory { get; set; }

    /// <summary>What keeps loads of one asset apart, each kept on its own - a picture taken as colors from the same one
    /// taken as data - compared by value; none where every load of it reads it alike.</summary>
    public virtual object Variant => null;
}
