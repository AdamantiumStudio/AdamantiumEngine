using Adamantium.UI.Core.Controls;

namespace Adamantium.UI.Core.Automation;

/// <summary>The peer of a <see cref="ContentControl"/>: called by its content when that is text - by the text its
/// template shows, where one shows it (a key said in words), else by the text itself.</summary>
public class ContentControlAutomationPeer : UIComponentAutomationPeer
{
    public ContentControlAutomationPeer(ContentControl owner) : base(owner)
    {
    }

    protected override string NameCore()
    {
        var control = (ContentControl)Owner;
        if (control.Content is not string text)
            return null;

        return control.ContentTemplate != null || control.ContentTemplateSelector != null ? TextOf(control) ?? text : text;
    }
}
