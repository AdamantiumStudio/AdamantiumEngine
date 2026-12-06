using System.Runtime.CompilerServices;
using Adamantium.UI.Core.Resources.Triggers;

namespace Adamantium.UI.Core.Resources;

public class Style : AdamantiumComponent
{
    internal const int ClassWeight = 1_000;
    private const int IdWeight = 1_000_000;
    private const int AuthoredWeight = 1_000_000_000;
    private const int ScopedWeight = 100_000_000;
    private const int ScopeStep = 10_000_000;
    private const int MaxScopeRank = (AuthoredWeight - ScopedWeight) / ScopeStep - 1;

    private Dictionary<AdamantiumProperty, ISetter> settersDict;
    private int _selectorBand = -1;
    private bool _themeOwned;
    private List<Style> _resolvedBases;

    private Tuple<IReadOnlyList<Style>, HashSet<string>[]> _setLater;

    private readonly ConditionalWeakTable<IFundamentalUIComponent, List<ITriggerActivator>> _activatorsByComponent = new();
    private readonly ConditionalWeakTable<IFundamentalUIComponent, AppliedBases> _basesByComponent = new();

    /// <summary>The band of this style given by a scope <paramref name="rank"/> steps in from the outermost one on an
    /// element's chain: above the theme's, below the element's own, and a nearer scope above any further out, however
    /// specific their selectors - specificity decides only within one scope.</summary>
    internal int GetScopedBand(int rank) => ScopedWeight + Math.Min(rank, MaxScopeRank) * ScopeStep + GetSelectorBand();

    /// <summary>The style a live resource written at <paramref name="priority"/> for <paramref name="token"/> is a
    /// contribution of - ranked among the element's styles like any other value of theirs; null for any other.</summary>
    internal static Style GetContributingStyle(ValuePriority priority, object token) =>
        priority is ValuePriority.Style or ValuePriority.TypeDefault ? token as Style : null;

    public Style()
    {
        settersDict = new Dictionary<AdamantiumProperty, ISetter>();
        Setters = new SetterCollection();
        Triggers = new TriggerCollection();
        Selector = new StyleSelector();
    }

    internal ITheme Theme { get; set; }

    public StyleSelector Selector { get; set; }

    /// <summary>Explicit style inheritance - the antidote to type matching being EXACT. The bases' setters and triggers
    /// apply FIRST, so this style overrides them; several compose like mixins, left to right. Found by exact type in the
    /// theme, recursively. Same type syntax as <see cref="Selector"/>. Under a selector that tests the element's
    /// properties ("TabControl[TabStripPlacement=Left]") the bases' triggers are in force only while the test holds, as
    /// this style's own are; the bases' setters apply as the bases' own, whatever the test says.</summary>
    public StyleSelector BasedOn { get; set; }

    public SetterCollection Setters { get; }

    public TriggerCollection Triggers { get; }

    public void Add(object child)
    {
        switch (child)
        {
            case Setter setter:
                Setters.Add(setter);
                break;
            case ITrigger trigger:
                Triggers.Add(trigger);
                break;
            default:
                throw new InvalidOperationException(
                    $"Type '{child?.GetType().FullName}' cannot be added to a Style."
                );
        }
    }

    public static void Apply(IFundamentalUIComponent component, params ReadOnlySpan<Style> styles)
    {
        foreach (var style in styles)
        {
            style.Attach(component);
        }
    }
    
    public static void UnApply(IFundamentalUIComponent component, params ReadOnlySpan<Style> styles)
    {
        foreach (var style in styles)
        {
            style.Detach(component);
        }
    }

    public void Attach(IFundamentalUIComponent component) => TryAttach(component);

    internal bool TryAttach(IFundamentalUIComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);

        if (!Selector.Match(component))
        {
            return false;
        }

        // Idempotent: undo a prior attach of THIS style to THIS component first (a theme swap re-applies without a
        // preceding detach), so activators + their subscriptions never accumulate across re-applies.
        ReleaseActivators(component);
        if (!HasBasesFor(component))
        {
            RemoveBaseContributions(component, TakeBackBases(component));
        }

        // BasedOn bases FIRST (base-first, mixin order), so this style's own setters/triggers - applied after - override
        // them. A base's contributions are tracked under THIS style, so Detach undoes them together. A base's setter of a
        // property a style later in the chain sets is passed over: both write the same slot, and a base's live resource
        // there wrote over the later value whenever the resource came in.
        var bases = GetBasesFor(component);
        var setLater = SetLater(bases);
        for (var i = 0; i < bases.Count; i++)
        {
            bases[i].ApplyContributions(component, this, setLater[i]);
        }

        ApplyContributions(component, this, null);
        return true;
    }

    private HashSet<string>[] SetLater(IReadOnlyList<Style> bases)
    {
        if (_setLater is { } known && ReferenceEquals(known.Item1, bases))
        {
            return known.Item2;
        }

        var result = new HashSet<string>[bases.Count];
        HashSet<string> later = null;
        for (var i = bases.Count; i > 0; i--)
        {
            var style = i < bases.Count ? bases[i] : this;
            if (!style.Selector.HasConditions && style.Setters.Count > 0)
            {
                // A set of its own per base: the one handed to the base before keeps only what is after that base.
                later = later == null ? [] : new HashSet<string>(later);
                foreach (var setter in style.Setters)
                {
                    // Classes are given, not set: every style's add up, and none is passed over.
                    if (setter.Property != FundamentalUIComponent.ClassesProperty.Name)
                    {
                        later.Add(setter.Property);
                    }
                }
            }

            result[i - 1] = later;
        }

        // One reference, written whole: styling runs on more than one thread.
        _setLater = Tuple.Create(bases, result);
        return result;
    }

    // Apply THIS style's own setters + triggers to `component`, tracked under `owner` (this, or - for a BasedOn base -
    // the deriving style, so the base's contribution is released together with it); setters of `skipped` properties are
    // passed over.
    private void ApplyContributions(IFundamentalUIComponent component, Style owner, HashSet<string> skipped)
    {
        if (Selector.HasConditions)
        {
            // The selector carries property conditions ("TabControl[TabStripPlacement=Left]"): its setters apply only
            // WHILE the conditions hold (and re-apply/undo as the properties change), so route them through the very
            // activator a MultiTrigger uses - at Trigger priority, which outranks an unconditional base style's setters.
            var gate = new MultiTrigger { Setters = Setters };
            gate.Conditions.AddRange(Selector.Conditions);
            owner.RecordActivator(component, gate.Apply(new StyleTriggerExecutionContext(component, owner.Theme)));
        }
        else
        {
            foreach (var setter in Setters)
            {
                if (skipped == null || !skipped.Contains(setter.Property))
                {
                    setter.Apply(component, owner, owner.Theme);
                }
            }
        }

        // Its triggers too are in force only while the selector's conditions hold, as its setters are: one watch of them
        // for all its triggers on this host, made before them. A base's triggers follow the conditions of the style it
        // is a base of as well; a base's setters do not - they apply as the base's, whatever that style's selector says.
        var conditions = Selector.Conditions;
        if (!ReferenceEquals(owner, this) && owner.Selector.HasConditions)
        {
            conditions = [.. conditions, .. owner.Selector.Conditions];
        }

        SelectorConditionActivator selectorConditions = null;
        if (conditions.Count > 0 && Triggers.Count > 0)
        {
            selectorConditions = new SelectorConditionActivator(component, conditions);
            selectorConditions.Activate();
            owner.RecordActivator(component, selectorConditions);
        }

        foreach (var trigger in Triggers)
        {
            var context = new StyleTriggerExecutionContext(component, owner.Theme) { SelectorConditions = selectorConditions };
            owner.RecordActivator(component, trigger.Apply(context));
        }
    }

    public void Detach(IFundamentalUIComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);

        // Undo own then base setters (bases were tracked under THIS style); ReleaseActivators tears down every activator
        // this style recorded (its own triggers AND any base triggers).
        RemoveContributions(component, this);
        RemoveBaseContributions(component, TakeBackBases(component));
        ReleaseActivators(component);
    }

    private void RemoveBaseContributions(IFundamentalUIComponent component, IReadOnlyList<Style> bases)
    {
        foreach (var baseStyle in bases)
        {
            baseStyle.RemoveContributions(component, this);
        }
    }

    // Undo THIS style's own SETTERS from `component` (tracked under `owner`). Conditioned styles applied their setters
    // through an activator, never unconditionally - those are torn down by ReleaseActivators, not here.
    private void RemoveContributions(IFundamentalUIComponent component, Style owner)
    {
        if (Selector.HasConditions) return;
        foreach (var setter in Setters)
        {
            setter.Remove(component, owner, owner.Theme);
        }
    }

    // The bases this style is BasedOn, base-first, deduped and recursive; empty when there is no BasedOn, the common
    // case. Memoized because a style's bases are constant for its lifetime - a theme swap builds fresh Style objects -
    // so thousands of identical containers do not each re-scan the theme.
    private IReadOnlyList<Style> ResolveBases() => _resolvedBases ??= CollectBases(Theme as Theme);

    private List<Style> CollectBases(Theme theme)
    {
        var result = new List<Style>();
        if (BasedOn is { Types.Count: > 0 } && theme != null)
        {
            var seen = new HashSet<Style> { this };   // guard against a self/cyclic BasedOn
            theme.CollectBasedOn(BasedOn, result, seen);
        }

        foreach (var baseStyle in result)
        {
            baseStyle.StampBand();
        }

        StampBand();
        return result;
    }

    private IReadOnlyList<Style> GetBasesFor(IFundamentalUIComponent component)
    {
        if (Theme != null || BasedOn is not { Types.Count: > 0 })
        {
            return ResolveBases();
        }

        var theme = GetThemeAt(component);
        var bases = CollectBases(theme);
        _basesByComponent.AddOrUpdate(component, new AppliedBases(theme, bases));
        return bases;
    }

    private IReadOnlyList<Style> TakeBackBases(IFundamentalUIComponent component)
    {
        if (!_basesByComponent.TryGetValue(component, out var applied))
        {
            return ResolveBases();
        }

        _basesByComponent.Remove(component);
        return applied.Bases;
    }

    private static Theme GetThemeAt(IFundamentalUIComponent component) =>
        (ThemeContext.For(component) as Theme)?.VariantRoot;

    /// <summary>The bases this style gave <paramref name="component"/> are still those of the theme in force there; when
    /// another theme came in, a style of no theme is to be attached anew.</summary>
    internal bool HasBasesFor(IFundamentalUIComponent component) =>
        !_basesByComponent.TryGetValue(component, out var applied)
        || ReferenceEquals(applied.Theme, GetThemeAt(component));

    private int StyleBandOfSelector()
    {
        var shallowest = int.MaxValue;
        foreach (var type in Selector.Types)
        {
            var depth = 0;
            for (var t = type.BaseType; t != null; t = t.BaseType) depth++;
            if (depth < shallowest) shallowest = depth;
        }

        var typeDepth = shallowest == int.MaxValue ? 0 : shallowest;
        var narrowing = Selector.Classes.Count + Selector.ClassGroups.Count + Selector.Conditions.Count;
        var identity = string.IsNullOrEmpty(Selector.Id) ? 0 : 1;

        return identity * IdWeight + narrowing * ClassWeight + typeDepth;
    }

    private void StampBand()
    {
        if (Selector.HasConditions)
        {
            Stamp(Setters);
        }

        foreach (var trigger in Triggers)
        {
            if (trigger?.Setters is { } setters)
            {
                Stamp(setters);
            }
        }
    }

    private void Stamp(IEnumerable<ISetter> setters)
    {
        foreach (var setter in setters)
        {
            setter.StyleBand = Band;
            if (setter is Setter owned)
            {
                owned.OwnerStyle = this;
            }
        }
    }

    internal void MarkThemeOwned() => _themeOwned = true;

    internal bool IsTypeDefault => GetSelectorBand() < ClassWeight;

    private int GetSelectorBand()
    {
        if (_selectorBand < 0) _selectorBand = StyleBandOfSelector();
        return _selectorBand;
    }

    internal int Band => (_themeOwned ? 0 : AuthoredWeight) + GetSelectorBand();

    // Add an activator to both the component's shared list (so a template-change reevaluation sees it) and this style's
    // own per-component record (so Detach/re-Attach can remove exactly the ones it added).
    private void RecordActivator(IFundamentalUIComponent component, ITriggerActivator activator)
    {
        GetOrCreateActiveActivators(component).Add(activator);
        _activatorsByComponent.GetValue(component, static _ => new List<ITriggerActivator>()).Add(activator);
    }

    // Deactivate + drop every activator this style put on the component (from both the shared list and its own record).
    private void ReleaseActivators(IFundamentalUIComponent component)
    {
        if (!_activatorsByComponent.TryGetValue(component, out var mine)) return;
        var all = GetActiveActivators(component);
        foreach (var activator in mine)
        {
            activator?.Deactivate();
            all?.Remove(activator);
        }
        _activatorsByComponent.Remove(component);
    }
    
    // Re-wire this component's style-trigger activators after its template changed: each tears down what it applied to
    // the OLD parts (and its subscriptions) and re-evaluates against the NEW template. Lets a runtime template swap stay
    // leak-free while a style's triggers target named parts of whatever template is currently applied.
    internal static void ReevaluateActivators(IFundamentalUIComponent component)
    {
        var activators = GetActiveActivators(component);
        if (activators == null) return;

        // By index: re-activating may give classes, whose restyle attaches and detaches styles - and their activators.
        for (var i = activators.Count - 1; i >= 0; i--)
        {
            if (i >= activators.Count) continue;
            var activator = activators[i];

            // Skip template-independent activators (no setter targets a named part): re-pointing them is needless, and
            // for a setter on Template itself it would re-swap the template from inside this very pass and recurse.
            if (activator is not { TargetsTemplateParts: true }) continue;
            activator.Deactivate();
            activator.Activate();
        }
    }

    // The component left / re-entered the visual tree. Style triggers are where a loading indicator's pulse actually
    // comes from (the theme runs it), so this is the half that matters most - see ITriggerActivator.SuspendActions.
    internal static void SuspendActivators(IFundamentalUIComponent component)
    {
        var activators = GetActiveActivators(component);
        if (activators == null) return;

        foreach (var activator in activators) activator?.SuspendActions();
    }

    internal static void ResumeActivators(IFundamentalUIComponent component)
    {
        var activators = GetActiveActivators(component);
        if (activators == null) return;

        foreach (var activator in activators) activator?.ResumeActions();
    }

    // A PLAIN FIELD on the component rather than an attached property, and that is measured: this is read once per node
    // on every attach and answers null for nearly all of them. A property read to be told "nothing here" was the largest
    // remaining item of the attach walk after the IsInitialized latch.
    private static List<ITriggerActivator> GetActiveActivators(IFundamentalUIComponent component)
    {
        return (component as FundamentalUIComponent)?.StyleActivators;
    }

    private static List<ITriggerActivator> GetOrCreateActiveActivators(IFundamentalUIComponent component)
    {
        if (component is not FundamentalUIComponent owner) 
            return new List<ITriggerActivator>();

        return owner.StyleActivators ??= new List<ITriggerActivator>();
    }

    public override string ToString()
    {
        return $"{Selector}";
    }
}