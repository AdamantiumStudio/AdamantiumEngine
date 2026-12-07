using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Core;

public interface IContentControl : IControl, IContainer
{
    [Content]
    object Content { get; set; }

    /// <summary>The template its content is shown through; null for none.</summary>
    DataTemplate ContentTemplate { get; set; }

    /// <summary>What picks the template its content is shown through, when no one template is set.</summary>
    DataTemplateSelector ContentTemplateSelector { get; set; }
}
