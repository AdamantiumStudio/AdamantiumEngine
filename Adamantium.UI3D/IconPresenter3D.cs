using Adamantium.Graphics;
using Adamantium.Graphics.Core.Assets;
using Adamantium.Mathematics;
using Adamantium.UI.Core;
using Adamantium.UI.Core.RoutedEvents;
using Serilog;

namespace Adamantium.UI3D;

/// <summary>An icon: a quest's mark, a goal, what the entity is. 32 points square unless given its own size; it takes no
/// room until its picture has loaded.</summary>
public sealed class IconPresenter3D : UIComponent3D
{
    public static readonly AdamantiumProperty IconPathProperty = AdamantiumProperty.Register(nameof(IconPath),
        typeof(string), typeof(IconPresenter3D), new PropertyMetadata(null, OnIconPathChanged));

    public static readonly AdamantiumProperty IconProperty = AdamantiumProperty.Register(nameof(Icon),
        typeof(Texture), typeof(IconPresenter3D), new PropertyMetadata(null));

    // The picture loaded from IconPath: kept here, not in Icon, so a load is no edit.
    private Texture _loaded;
    private Task<Texture> _loading;
    private string _loadingAsset;
    private string _failedAsset;

    /// <summary>The picture's asset, by its name with its extension: PNG, JPEG and the other formats the engine reads.
    /// Naming another lets go of the picture loaded from the last one.</summary>
    public string IconPath
    {
        get => GetValue<string>(IconPathProperty);
        set => SetValue(IconPathProperty, value);
    }

    /// <summary>A picture set in code, drawn instead of the one <see cref="IconPath"/> names.</summary>
    public Texture Icon
    {
        get => GetValue<Texture>(IconProperty);
        set => SetValue(IconProperty, value);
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

        var size = Pixels(32, context.Scale);
        return new SizeF(size, size);
    }

    protected override void OnRender(IDrawingContext context)
    {
        // At its own size, at the start of its room: stretching gives it room, not a bigger or squashed picture.
        if (Picture is { } picture)
        {
            var bounds = Bounds;
            var size = DesiredSize;
            context.DrawImage(picture, new RectangleF(bounds.X, bounds.Y, MathF.Min(size.Width, bounds.Width),
                MathF.Min(size.Height, bounds.Height)));
        }
    }

    private static void OnIconPathChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is IconPresenter3D icon)
        {
            icon._loaded = null;
            icon._loading = null;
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
