using Adamantium.Core.Collections;
using Adamantium.Core.TypeParsing;
using Adamantium.UI.Core.Resources.Triggers;
using Adamantium.UI.Core.TypeParsers;

namespace Adamantium.UI.Core.Resources;

/// <summary>A style's match rule: an AND of type, class and id facets. Property conditions
/// (<c>"TabControl[TabStripPlacement=Left]"</c>) do not gate <see cref="Match"/>; setters apply only while they hold.</summary>
[TypeParser(typeof(SelectorParser))]
public class StyleSelector
{
    public StyleSelector()
    {
        Types = new TypesCollection();
        Classes = new Classes();
        ClassGroups = new TrackingCollection<ClassGroup>();
        Conditions = [];
        Ancestors = [];
    }

    /// <summary>What must stand above the element, outermost first: <c>"PrintDialog Button.Link"</c> is a
    /// <c>Button.Link</c> with a <c>PrintDialog</c> somewhere above it. Empty for a selector of the element alone.</summary>
    public List<StyleSelector> Ancestors { get; }

    public bool HasAncestors => Ancestors.Count > 0;

    public TypesCollection Types { get; }

    public Classes Classes {get;}

    public TrackingCollection<ClassGroup> ClassGroups { get; }

    public string Id { get; set; }

    /// <summary>Property=value tests from a <c>[Prop=Value]</c> selector fragment. Not part of <see cref="Match"/> (which
    /// decides attachment, structurally); they gate the style's setters at runtime - see Style.Attach.</summary>
    public List<Condition> Conditions { get; }

    public bool HasConditions => Conditions.Count > 0;

    // Attachment ("does this style bind to this control") is purely STRUCTURAL - type/class/id. Property conditions are a
    // runtime gate on the setters, not on attachment, so a "TabControl[TabStripPlacement=Left]" style attaches to every
    // TabControl and its setters switch in/out as the placement changes. (A condition-only selector, no structural facet,
    // matches every control and is gated entirely by its conditions.)
    public bool Match(IFundamentalUIComponent control)
    {
        // An empty selector (no facet at all) matches nothing.
        if (Types.Count == 0 && Classes.Count == 0 && ClassGroups.Count == 0 && Id == null && Conditions.Count == 0)
            return false;

        // AND of every specified facet. Type match is is-a and decides only candidacy; Theme.FindStylesForComponent keeps
        // just the nearest styled ancestor's type styles.
        if (Types.Count > 0 && !IsOfAType(control.GetType())) return false;
        if (Id != null && control.Id != Id) return false;
        if (Classes.Count > 0 && !HasAllClasses(control)) return false;
        if (ClassGroups.Count > 0 && !ContainsClassGroup(control)) return false;
        return Ancestors.Count == 0 || HasAncestorsAbove(control);
    }

    // By index, not Any or foreach: asked of every element of every style, and of each one above it for a style with
    // ancestors - the collection's enumerator is an object and takes a lock.
    private bool IsOfAType(Type type)
    {
        for (var i = 0; i < Types.Count; i++)
        {
            if (Types[i].IsAssignableFrom(type))
                return true;
        }

        return false;
    }

    // Up from the element, the innermost ancestor part first: each found lets the search go on above it for the next.
    private bool HasAncestorsAbove(IFundamentalUIComponent control)
    {
        var next = Ancestors.Count - 1;
        for (var node = ParentOf(control); node != null && next >= 0; node = ParentOf(node))
        {
            if (Ancestors[next].Match(node))
            {
                next--;
            }
        }

        return next < 0;
    }

    /// <summary>The element above <paramref name="node"/>, as resources are looked up: its logical parent, else its visual
    /// one - a part of a template has only that.</summary>
    internal static IFundamentalUIComponent ParentOf(IFundamentalUIComponent node) =>
        node.LogicalParent ?? (node as IUIComponent)?.VisualParent;

    // How closely this selector's type facet matches a control's runtime type: 0 = the selector targets the EXACT type,
    // N = it targets a type N inheritance steps up (a base). A selector with no type facet (class/id/condition only) is
    // the least type-specific. Used to order overlapping matched styles base-first so the most-derived one applies last.
    public int SpecificityDistance(Type controlType)
    {
        if (Types.Count == 0) return int.MaxValue;
        var best = int.MaxValue;
        foreach (var t in Types)
        {
            var distance = 0;
            for (var cur = controlType; cur != null; cur = cur.BaseType, distance++)
            {
                if (cur == t) { if (distance < best) best = distance; break; }
            }
        }
        return best;
    }

    private bool HasAllClasses(IFundamentalUIComponent control)
    {
        // A component with no classes cannot have all of a non-empty set - answer without building its collection.
        if (!control.HasClassNames) return Classes.Count == 0;

        foreach (var @class in Classes)
        {
            if (!control.ClassNames.Contains(@class)) return false;
        }

        return true;
    }

    private bool ContainsClassGroup(IFundamentalUIComponent control)
    {
        // Answer without building the collection - and answer EXACTLY what the loop below answers for an empty one:
        // `All` over an empty sequence is true, so a class-less component matches the first group there is. That reads
        // like a bug (a group selector matching everything that names no class at all), but changing it is not this
        // change's business, so the shortcut reproduces it rather than quietly fixing it.
        if (!control.HasClassNames) return ClassGroups.Count > 0;

        var classes = control.ClassNames;
        foreach (var group in ClassGroups)
        {
            var result = classes.All(x => group.GetElements().Contains(x));
            if (result)
            {
                return true;
            }
        }

        return false;
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(Types, Classes, ClassGroups, Id, Conditions.Count, Ancestors.Count);
    }

    public override string ToString()
    {
        var conditions = Conditions.Count == 0
            ? string.Empty
            : " [" + string.Join("][", Conditions.Select(c => $"{c.Property}={c.Value}")) + "]";
        var ancestors = Ancestors.Count == 0 ? string.Empty : string.Join("  ", Ancestors) + "  ";
        return $"{ancestors}{Types} {Classes} {Id}{conditions}";
    }
}
