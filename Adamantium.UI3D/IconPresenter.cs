using Adamantium.Graphics;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Mathematics;
using Adamantium.MVVM;
using Serilog;

namespace Adamantium.UI3D;

/// <summary>An icon over its entity: a quest's mark, a goal, what the entity is. As big as the style's icon; it takes no
/// room until its picture has loaded.</summary>
[ViewModel]
public sealed partial class IconPresenter : UIComponent3D
{
    // The picture loaded from IconPath: kept here, not in Icon, so a load is no edit of the scene.
    private Texture _loaded;
    private Task<Texture> _loading;
    private string _loadingAsset;
    private string _failedAsset;

    /// <summary>The picture's asset, by its name with its extension: PNG, JPEG and the other formats the engine reads.
    /// Naming another lets go of the picture loaded from the last one.</summary>
    [Bindable]
    public partial string IconPath { get; set; }

    /// <summary>A picture set in code, drawn instead of the one <see cref="IconPath"/> names. Not kept in the scene's
    /// file.</summary>
    [Bindable]
    public partial Texture Icon { get; set; }

    // Naming another picture lets go of the one loaded from the last.
    partial void OnIconPathChanged(string value)
    {
        _loaded = null;
        _loading = null;
    }

    // Its picture: the one set in code, else the one loaded; none while it loads or when it did not load.
    private Texture Picture => Icon is { IsDisposed: false } icon ? icon
        : _loaded is { IsDisposed: false } loaded ? loaded : null;

    protected override SizeF MeasureOverride(SizeF availableSize, ILayoutContext context)
    {
        Load(context.Assets);
        if (Picture == null)
        {
            return default;
        }

        var size = Pixels(ShownStyle.IconSize, context.Scale);
        return new SizeF(size, size);
    }

    protected override void OnRender(IDrawingContext context)
    {
        if (Picture is { } picture)
        {
            context.DrawImage(picture, Bounds);
        }
    }

    // Asks the assets for the named picture, once, and takes it when it has come.
    private void Load(IAssetService assets)
    {
        var asset = IconPath;
        if (Picture != null || string.IsNullOrEmpty(asset) || asset == _failedAsset || assets == null)
        {
            return;
        }

        if (_loading == null || _loadingAsset != asset)
        {
            _loadingAsset = asset;
            _loading = assets.LoadAsync<Texture>(asset, TextureLoadOptions.Colors);
        }

        if (!_loading.IsCompleted)
        {
            return;
        }

        var loaded = _loading;
        _loading = null;
        if (loaded.IsCompletedSuccessfully)
        {
            _loaded = loaded.Result;
        }
        else
        {
            _failedAsset = asset;
            Log.Logger.Error(loaded.Exception?.GetBaseException(), "The icon {Asset} did not load", asset);
        }
    }
}
