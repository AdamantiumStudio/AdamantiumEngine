using Adamantium.Graphics;
using Adamantium.MVVM;

namespace Adamantium.UI3D;

/// <summary>An icon over its entity: a quest's mark, a goal, what the entity is. Drawn at the style's icon size.</summary>
[ViewModel]
public sealed partial class IconPresenter : Control
{
    /// <summary>The picture's asset, by its name with its extension: PNG, JPEG and the other formats the engine reads.
    /// Naming another lets go of the picture loaded from the last one.</summary>
    [Bindable]
    public partial string IconPath { get; set; }

    /// <summary>The picture drawn: loaded from <see cref="IconPath"/> when it names one, else one set in code. Not kept
    /// in the scene's file.</summary>
    [Bindable]
    public partial Texture Icon { get; set; }

    partial void OnIconPathChanged(string value) => Icon = null;
}
