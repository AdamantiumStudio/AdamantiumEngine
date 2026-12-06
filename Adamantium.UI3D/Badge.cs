using Adamantium.MVVM;

namespace Adamantium.UI3D;

/// <summary>A number on the style's badge background over its entity: a level, how many are in a stack.</summary>
[ViewModel]
public sealed partial class Badge : Control
{
    /// <summary>The number shown; nothing is shown for 0.</summary>
    [Bindable]
    public partial int Count { get; set; }
}
