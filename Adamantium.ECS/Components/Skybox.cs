using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.MVVM;

namespace Adamantium.ECS.Components;

/// <summary>What lies far off round the scene on every side: a cube drawn behind everything, which physical surfaces
/// take their light and reflections from, turned as its entity and its parents are. A scene shows one enabled skybox:
/// enabling one disables the scene's others. A scene given several enabled at once - loaded so, or a tree with one put
/// into it - shows the first of them, and the log says so.</summary>
[ViewModel]
[InspectorComponent(ComponentGroups.Environment, Icon = EntityIconKeys.Skybox)]
public sealed partial class Skybox : ActivatableComponent
{
    public Skybox()
    {
        Strength = 1;
    }

    /// <summary>The cube drawn, in linear light: loaded from <see cref="TexturePath"/> when it names one, else one made
    /// in code. Its faces are laid out as cube files are: +Y up, +X right, +Z ahead. Not saved in the scene's file.
    /// </summary>
    [Bindable]
    public partial ITexture Texture { get; set; }

    /// <summary>The asset of the cube, by its name with its extension; none for a cube made in code. Naming another
    /// lets go of the cube loaded from the last one.</summary>
    [Bindable]
    public partial string TexturePath { get; set; }

    /// <summary>How bright the skybox is, as a light and as a background: 1 as it is.</summary>
    [Bindable]
    public partial float Strength { get; set; }

    partial void OnTexturePathChanged(string value) => Texture = null;

    // Enabled, it is the one its scene shows: the others are disabled.
    protected override void OnEnabledChanged()
    {
        base.OnEnabledChanged();
        if (!IsEnabled || Owner?.Scene is not { } scene)
        {
            return;
        }

        foreach (var other in scene.Components.Of<Skybox>())
        {
            if (other != this)
            {
                other.IsEnabled = false;
            }
        }
    }

    // An entity with nothing else of its own is shown as a skybox while it has one; a light or a model keeps its icon.
    protected override void OnOwnerChanged(Entity oldOwner, Entity newOwner)
    {
        base.OnOwnerChanged(oldOwner, newOwner);
        if (oldOwner is { IconKey: EntityIconKeys.Skybox })
        {
            oldOwner.IconKey = EntityIconKeys.Entity;
        }

        if (newOwner is { IconKey: null or EntityIconKeys.Entity })
        {
            newOwner.IconKey = EntityIconKeys.Skybox;
        }
    }
}
