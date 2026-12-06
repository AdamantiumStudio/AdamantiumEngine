using Adamantium.MVVM;

namespace Adamantium.UI3D;

/// <summary>A line of text over its entity: a name, a title, what the entity is.</summary>
[ViewModel]
public sealed partial class TextBlock : Control
{
    /// <summary>The text shown; nothing for null or empty.</summary>
    [Bindable]
    public partial string Text { get; set; }
}
