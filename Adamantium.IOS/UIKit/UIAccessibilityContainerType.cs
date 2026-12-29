namespace Adamantium.IOS.UIKit;

/// <summary>What a container of elements is, for the reader to say as it enters.</summary>
public enum UIAccessibilityContainerType
{
    None,

    /// <summary>A table, which tells its cells by row and column
    /// (<see cref="UIAccessibilityElement.TableProtocol"/>).</summary>
    DataTable,

    List,
    Landmark,

    /// <summary>Elements that belong together under the label of the container.</summary>
    SemanticGroup
}
