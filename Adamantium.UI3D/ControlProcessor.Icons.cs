using Adamantium.Graphics;
using Adamantium.Graphics.Core.Assets;
using Serilog;

namespace Adamantium.UI3D;

public sealed partial class ControlProcessor
{
    // A picture being loaded for an icon, and the asset the icon named then.
    private readonly record struct PictureLoad(string Asset, Task<Texture> Task);

    private readonly Dictionary<IconPresenter, PictureLoad> _loading = [];
    private readonly HashSet<string> _failed = [];
    private readonly List<IconPresenter> _loaded = [];

    // The icon's picture; null while it loads, or when it names none or one that did not load.
    private Texture IconOf(IconPresenter icon)
    {
        if (icon.Icon is { IsDisposed: false } texture)
        {
            return texture;
        }

        var asset = icon.IconPath;
        if (string.IsNullOrEmpty(asset) || _failed.Contains(asset))
        {
            return null;
        }

        if (!_loading.TryGetValue(icon, out var pending) || pending.Asset != asset)
        {
            _loading[icon] = new PictureLoad(asset, Assets.LoadAsync<Texture>(asset, TextureLoadOptions.Colors));
        }

        TakeLoaded();
        return icon.Icon is { IsDisposed: false } loaded ? loaded : null;
    }

    private void TakeLoaded()
    {
        foreach (var (icon, pending) in _loading)
        {
            if (pending.Task.IsCompleted)
            {
                _loaded.Add(icon);
            }
        }

        foreach (var icon in _loaded)
        {
            var pending = _loading[icon];
            var asset = pending.Asset;
            var loading = pending.Task;
            _loading.Remove(icon);
            if (loading.IsCompletedSuccessfully)
            {
                if (icon.IconPath == asset)
                {
                    icon.Icon = loading.Result;
                }
            }
            else if (_failed.Add(asset))
            {
                Log.Logger.Error(loading.Exception?.GetBaseException(), "The icon {Asset} did not load", asset);
            }
        }

        _loaded.Clear();
    }
}
