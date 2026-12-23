namespace Adamantium.Graphics.Core.Assets;

/// <summary>What an asset in a folder is, by its file.</summary>
public enum AssetKind
{
    Other,

    /// <summary>A model's asset file (.aemf).</summary>
    Model,

    Image,

    Font,

    Sound,

    /// <summary>A scene file (.ascene), its picture a .png of its name beside it.</summary>
    Scene,

    /// <summary>A prefab's file (.aprefab), its picture a .png of its whole name beside it.</summary>
    Prefab
}
