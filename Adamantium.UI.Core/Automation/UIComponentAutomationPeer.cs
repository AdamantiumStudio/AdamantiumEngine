using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.UI.Controls.Base;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;

namespace Adamantium.UI.Controls.Automation;

/// <summary>The peer of an element of the visual tree. It reads its state off the element, and its children are the peers
/// of the nearest elements below that have one, looking through panels, borders and presenters.</summary>
public class UIComponentAutomationPeer : AutomationPeer
{
    public UIComponentAutomationPeer(UIComponent owner)
    {
        Owner = owner;
    }

    public UIComponent Owner { get; }

    public override AutomationControlType ControlType => AutomationControlType.Custom;

    /// <summary>The name set on the element, else the text of the label it is labeled by, else what the peer reads from
    /// the element itself, else its tooltip when that is text - the one word an icon-only button has - else what its
    /// parent calls it: a cell's editor goes by its column.</summary>
    public override string Name => AutomationProperties.GetName(Owner) ?? LabelText() ?? NameCore() ??
                                   Owner.GetValue(InputUIComponent.ShownToolTipProperty) as string ??
                                   (GetParent() as UIComponentAutomationPeer)?.NameForChild(this) ?? string.Empty;

    /// <summary>What a child of this element that names nothing itself is called; null, the default, leaves it unnamed.</summary>
    protected internal virtual string NameForChild(AutomationPeer child) => null;

    public override string AutomationId => AutomationProperties.GetAutomationId(Owner) ?? Owner.Name ?? string.Empty;

    public override string HelpText => AutomationProperties.GetHelpText(Owner) ?? string.Empty;

    /// <summary>The element's key tip, when it wears one.</summary>
    public override string AccessKey => Owner.GetValue(UIComponent.AutomationAccessKeyProperty) as string ?? string.Empty;

    public override string ClassName => Owner.GetType().Name;

    public override Rect BoundingRectangle => ScreenBounds(Owner);

    public override bool IsEnabled => Owner.IsEnabled;

    public override bool IsOffscreen
    {
        get
        {
            if (!Owner.IsAttachedToVisualTree)
            {
                return true;
            }

            for (IUIComponent node = Owner; node != null; node = node.VisualParent)
            {
                if (node.Visibility != Visibility.Visible)
                {
                    return true;
                }
            }

            var size = Owner.RenderSize;
            return size.Width <= 0 || size.Height <= 0 || OutsideWhatShowsIt();
        }
    }

    public override bool HasKeyboardFocus => Owner is IInputComponent { IsKeyboardFocused: true };

    public override bool IsKeyboardFocusable => Owner is IInputComponent { Focusable: true } && Owner.IsEnabled;

    public override IReadOnlyList<AutomationPeer> GetChildren() => ChildrenCore();

    public override AutomationPeer GetParent()
    {
        for (var node = Owner.VisualParent as UIComponent; node != null; node = node.VisualParent as UIComponent)
        {
            if (node.GetAutomationPeer() is { } peer)
            {
                return peer;
            }
        }

        return null;
    }

    public override void SetFocus() => (Owner as IInputComponent)?.Focus();

    public override void ShowContextMenu()
    {
        if (!InputUIComponent.OpenContextMenu(Owner))
        {
            base.ShowContextMenu();
        }
    }

    /// <summary>What the element is called when <see cref="AutomationProperties.NameProperty"/> does not say. Nothing by
    /// default.</summary>
    protected virtual string NameCore() => null;

    /// <summary>The peers below this one: by default those of the nearest descendants that have one.</summary>
    protected virtual IReadOnlyList<AutomationPeer> ChildrenCore()
    {
        var children = new List<AutomationPeer>();
        Collect(Owner, children);
        return children;
    }

    /// <summary>How many of the owner's own units one screen pixel is, across and down.</summary>
    protected Vector2<double> UnitsPerPixel()
    {
        var bounds = BoundingRectangle;
        return new Vector2<double>(bounds.Width > 0 ? Owner.RenderSize.Width / bounds.Width : 1,
            bounds.Height > 0 ? Owner.RenderSize.Height / bounds.Height : 1);
    }

    /// <summary>The text of the first shown text block under <paramref name="element"/>, depth first: the label a
    /// templated control shows.</summary>
    protected static string TextOf(IUIComponent element)
    {
        foreach (var child in element.VisualChildren)
        {
            if (child.Visibility != Visibility.Visible)
            {
                continue;
            }

            if (child is UIComponent component && component.AutomationLabel is { Length: > 0 } text)
            {
                return text;
            }

            if (TextOf(child) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static Rect ScreenBounds(UIComponent element) =>
        ScreenRect(element, new Rect(0, 0, element.RenderSize.Width, element.RenderSize.Height));

    /// <summary>A rectangle in <paramref name="element"/>'s own units, on screen in pixels.</summary>
    protected static Rect ScreenRect(UIComponent element, Rect local)
    {
        var root = element.RootVisual;
        if (root == null)
        {
            return Rect.Empty;
        }

        var world = element.WorldTransform;
        Vector2<double>[] corners = [new(local.X, local.Y), new(local.Right, local.Y), new(local.X, local.Bottom), new(local.Right, local.Bottom)];
        var left = double.MaxValue;
        var top = double.MaxValue;
        var right = double.MinValue;
        var bottom = double.MinValue;
        foreach (var corner in corners)
        {
            var client = Vector3F.TransformCoordinate(new Vector3F((float)corner.X, (float)corner.Y, 0), world);
            var screen = root.PointToScreen(new Vector2<double>(client.X, client.Y));
            left = Math.Min(left, screen.X);
            top = Math.Min(top, screen.Y);
            right = Math.Max(right, screen.X);
            bottom = Math.Max(bottom, screen.Y);
        }

        return new Rect(left, top, right - left, bottom - top);
    }

    /// <summary>A point on screen in <paramref name="element"/>'s own units.</summary>
    protected static Vector2<double> LocalPoint(UIComponent element, PixelPoint screen)
    {
        var client = element.RootVisual?.PointToClient(screen) ?? Vector2<double>.Zero;
        var local = Vector3F.TransformCoordinate(new Vector3F((float)client.X, (float)client.Y, 0),
            Matrix4x4F.Invert(element.WorldTransform));
        return new Vector2<double>(local.X, local.Y);
    }

    private bool OutsideWhatShowsIt()
    {
        var bounds = ScreenBounds(Owner);
        for (var node = Owner.VisualParent as UIComponent; node != null; node = node.VisualParent as UIComponent)
        {
            if ((node.ClipToBounds || node.VisualParent == null) && !bounds.Intersects(ScreenBounds(node)))
            {
                return true;
            }
        }

        return false;
    }

    private string LabelText()
    {
        var label = AutomationProperties.GetLabeledBy(Owner);
        if (label == null)
        {
            return null;
        }

        return (label as UIComponent)?.GetAutomationPeer()?.Name is { Length: > 0 } name ? name : TextOf(label);
    }

    /// <summary>Adds the peers of the nearest elements below <paramref name="element"/> that have one.</summary>
    protected static void Collect(IUIComponent element, List<AutomationPeer> into)
    {
        if (element is UIComponent ordered && ordered.CollectAutomationPeers(into))
        {
            return;
        }

        foreach (var child in element.VisualChildren)
        {
            // A container waiting in its list's pool for the next item still holds the last one's elements: no part of
            // the list until it is handed out again.
            if (child is UIComponent { Lifecycle: not VisualLifecycle.Recycled } component)
            {
                CollectOne(component, into);
            }
        }
    }

    /// <summary>Adds the peer of <paramref name="component"/>, or of the nearest elements below it that have one.</summary>
    internal static void CollectOne(UIComponent component, List<AutomationPeer> into)
    {
        if (component.GetAutomationPeer() is { } peer)
        {
            into.Add(peer);
        }
        else
        {
            Collect(component, into);
        }
    }
}
