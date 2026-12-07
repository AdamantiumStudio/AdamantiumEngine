using System.Collections.Generic;
using System.Collections.Specialized;
using Adamantium.Core.Collections;
using Adamantium.UI.Core.Collections;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.Resources.Triggers;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core;

public abstract class FundamentalUIComponent : AnimatableUIComponent, IFundamentalUIComponent
{
    private StylesCollection _attachedStyles;
    private Classes _classNames;
    private Classes _ownClasses;
    private Dictionary<object, Classes> _givers;
    private HashSet<string> _givenClasses;
    private bool _restyleWhenStyled;
    private List<Style> _attaching;
    private IFundamentalUIComponent parent;
    private TrackingCollection<IFundamentalUIComponent> logicalChildren;
    private Dictionary<object, Action> _follows;
    private Dictionary<Style, int> _scopedBands;
    private bool _underScope;
    private int _styledInThemeVersion = ThemeManager.Version;
    private string _readInLanguage = Adamantium.Localization.Languages.Current;

    public static readonly AdamantiumProperty NameProperty = AdamantiumProperty.Register(nameof(Name),
        typeof(String), typeof(FundamentalUIComponent), new PropertyMetadata(String.Empty));
        
    public static readonly AdamantiumProperty StylesProperty =
        AdamantiumProperty.RegisterReadOnly(nameof(Styles), typeof(StylesCollection), typeof(FundamentalUIComponent));

    public static readonly AdamantiumProperty BehaviorsProperty =
        AdamantiumProperty.RegisterReadOnly(nameof(Behaviors), typeof(BehaviorCollection), typeof(FundamentalUIComponent));

    public static readonly AdamantiumProperty TriggersProperty =
        AdamantiumProperty.RegisterReadOnly(nameof(Triggers), typeof(TriggerCollection), typeof(FundamentalUIComponent));
    
    public static readonly AdamantiumProperty DataContextProperty = AdamantiumProperty.Register(nameof(DataContext),
        typeof(object), typeof(FundamentalUIComponent),
        new PropertyMetadata(null, PropertyMetadataOptions.Inherits, DataContextChangedCallBack));
    
    public static readonly AdamantiumProperty ClassesProperty = AdamantiumProperty.Register(nameof(Classes),
        typeof(Classes), typeof(FundamentalUIComponent),
        new PropertyMetadata(null, ClassesChangedCallBack));
    
    public static readonly AdamantiumProperty IdProperty = AdamantiumProperty.Register(nameof(Id),
        typeof(String), typeof(FundamentalUIComponent), new PropertyMetadata(String.Empty));
    
    public static readonly AdamantiumProperty AllowDropProperty = AdamantiumProperty.Register(nameof(AllowDrop),
        typeof(Boolean), typeof(FundamentalUIComponent), new PropertyMetadata(true));

    private static void DataContextChangedCallBack(AdamantiumComponent adamantiumAdamantiumComponent, AdamantiumPropertyChangedEventArgs e)
    {
        var o = adamantiumAdamantiumComponent as FundamentalUIComponent;
        o?.DataContextChanged?.Invoke(o, e);
        o?.UpdateDataContext();
    }
    
    private static void ClassesChangedCallBack(AdamantiumComponent adamantiumAdamantiumComponent, AdamantiumPropertyChangedEventArgs e)
    {
        var o = adamantiumAdamantiumComponent as FundamentalUIComponent;
        if (o == null) return;

        // The component's own collection stays watched for good: set as the value, it is neither watched twice nor let go.
        if (e.OldValue is Classes oldClasses && !ReferenceEquals(oldClasses, o._ownClasses))
        {
            oldClasses.CollectionChanged -= o.ClassesCollectionChanged;
        }

        var from = e.OldValue as Classes ?? o._ownClasses;
        var to = e.NewValue as Classes;
        if (to != null && !ReferenceEquals(to, o._ownClasses))
        {
            if (!ReferenceEquals(from, to)) o.CarryGivenClasses(from, to);
            to.CollectionChanged += o.ClassesCollectionChanged;
        }
        else if (o._givenClasses is { Count: > 0 } && !ReferenceEquals(from, to ?? o._ownClasses))
        {
            var own = o.OwnClasses();
            own.CollectionChanged -= o.ClassesCollectionChanged;
            o.CarryGivenClasses(from, own);
            own.CollectionChanged += o.ClassesCollectionChanged;
        }

        o.SyncClassNames();
    }

    /// <summary>Adds the style set <typeparamref name="T"/> to every theme of the application (see
    /// <see cref="IThemeManager.AddStyleSet{T}()"/>). What a control of a library calls from its static constructor to
    /// have its look in whichever theme is current; nothing before an application exists.</summary>
    protected static void AddStyleSetToThemes<T>() where T : StyleSet, new()
    {
        UIAppContext.Current?.ThemeManager?.AddStyleSet<T>();
    }

    /// <summary>Adds a style set per theme (see <see cref="IThemeManager.AddStyleSet{T}(IReadOnlyDictionary{Type, Type})"/>):
    /// the set <paramref name="byTheme"/> gives for each theme it names by type, <typeparamref name="T"/> for every
    /// other.</summary>
    protected static void AddStyleSetToThemes<T>(IReadOnlyDictionary<Type, Type> byTheme) where T : StyleSet, new()
    {
        UIAppContext.Current?.ThemeManager?.AddStyleSet<T>(byTheme);
    }

    // Created lazily. The getters materialize, since generated markup calls element.Behaviors.Add(x); engine code that
    // only checks presence uses the Has* members or the field.

    public BehaviorCollection Behaviors
    {
        get
        {
            var behaviors = GetValue<BehaviorCollection>(BehaviorsProperty);
            if (behaviors == null)
            {
                SetReadOnlyValue(BehaviorsProperty, behaviors = new BehaviorCollection(this));
            }

            return behaviors;
        }
    }

    private List<ITriggerActivator> _triggerActivators;

    /// <summary>The activators the STYLES applied to this component, as opposed to <see cref="_triggerActivators"/>
    /// which are its own element triggers. A plain field for the same reason that one is: the attach walk asks every
    /// node for it, and for most of them the answer is null.</summary>
    internal List<ITriggerActivator> StyleActivators;

    /// <summary>
    /// Triggers declared directly on this control - the logical, theme-independent layer (vs template/style triggers
    /// which belong to a theme). They act on the control itself (self scope), are applied when it joins a live logical
    /// tree, and are deactivated when it leaves.
    /// </summary>
    public TriggerCollection Triggers
    {
        get
        {
            var triggers = GetValue<TriggerCollection>(TriggersProperty);
            if (triggers == null)
            {
                SetReadOnlyValue(TriggersProperty, triggers = new TriggerCollection());
            }

            return triggers;
        }
    }

    /// <summary>The triggers WITHOUT materializing them - null when this component never declared any. `ApplyTriggers`
    /// runs on every attach for every node, so reading it through <see cref="Triggers"/> would build a collection for
    /// each one just to find it empty, which is the whole cost this laziness exists to avoid.</summary>
    private TriggerCollection TriggersOrNull => GetValue<TriggerCollection>(TriggersProperty);

    /// <summary>What the `DataContext` callback actually does is raise <see cref="DataContextChanged"/> and re-resolve
    /// this element's bindings. An element with neither has nothing to be told, and the walk goes straight to its
    /// children - which is where the bindings usually are. Every other property answers as before.</summary>
    protected override bool NeedsInheritedCallback(AdamantiumProperty property)
        => property != DataContextProperty
           || DataContextChanged != null
           || BindingEngine.HasBindings(this);

    private void UpdateDataContext()
    {
        // Re-resolve this element's own bindings against the new context. Propagation to logical children is handled by
        // value inheritance (resolved on read from the InheritanceParent chain), not an explicit push — which also keeps a
        // child's locally-set DataContext intact and works regardless of build order.
        BindingEngine.RefreshBindings(this);
    }

    private void StylesOnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
            {
                // Through AttachStyles so the style is tracked and re-applied after the theme on every re-theme.
                var styles = e.NewItems?.Cast<Style>().ToArray();
                if (styles is { Length: > 0 }) AttachStyles(styles);
                break;
            }
            case NotifyCollectionChangedAction.Remove:
            {
                // OldItems for a Remove (NewItems is null here); detach so the tracked style + its contribution are undone.
                var styles = e.OldItems?.Cast<Style>().ToArray();
                if (styles is { Length: > 0 }) DetachStyles(styles);
                break;
            }
        }
    }

    // Only the collection in force restyles: the component's own, under classes set, waits.
    private void ClassesCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (ReferenceEquals(sender, ClassesInForce))
        {
            SyncClassNames();
        }
    }

    // The settable Classes property (markup/binding) carries the author's intent; ClassNames is the collection selectors
    // read (Selector.Match). Mirror one into the other so a class set in markup - e.g. <ProgressBar Classes="Ring"/> -
    // actually activates the ".Ring" styles. Without this the two collections drift and class selectors never match.
    private void SyncClassNames()
    {
        // Nothing to mirror INTO and nothing to mirror FROM: don't build the collection just to discover that. The guard
        // used to be `ClassNames == null` (the default-value callback can fire from the base ctor); a materializing
        // getter would have made that dead code AND allocated on every component that never names a class.
        var classes = ClassesInForce;
        if (_classNames == null && classes is not { Count: > 0 })
        {
            return;
        }

        if (classes == null ? ClassNames.Count == 0 : ClassNames.SequenceEqual(classes))
        {
            return;
        }

        ClassNames.Clear();
        foreach (var name in classes ?? [])
        {
            ClassNames.Add(name);
        }

        if (IsStyleApplied || _attachedStyles is { Count: > 0 } || StylesOrNull is { Count: > 0 })
        {
            _restyleWhenStyled |= !IsStyleApplied;
            RestyleForClasses();
        }
    }

    private void RestyleForClasses()
    {
        // What is under it may match a style that names an ancestor by its classes or id: it gains or loses that style.
        if (HasChildren && ThemeContext.For(this) is { NamesAncestorsByClassOrId: true })
        {
            InvalidateChildrenStyles([this]);
        }

        // Not styled yet: the theme's and the scopes' styles are not known, so those attached stay for the styling to sort.
        var applied = IsStyleApplied;
        var theme = applied ? ThemeContext.For(this) : null;
        var incoming = theme?.FindStylesForComponent(this) ?? [];
        var own = StylesOrNull;
        var scoped = applied ? GetScopedStyles() : null;

        for (var i = (_attachedStyles?.Count ?? 0) - 1; i >= 0; i--)
        {
            // A style taken off takes its classes, which restyles again and may take off more under this loop.
            if (_attachedStyles == null || i >= _attachedStyles.Count || _attachedStyles[i] is not { } style) continue;

            var stays = IsScoped(style)
                ? !applied || IsScopedStyleKept(style, scoped)
                : style.Selector.Match(this) &&
                  (style.Theme == null || !applied || Array.IndexOf(incoming, style) >= 0);
            if (!stays)
            {
                DetachStyles(style);
            }
        }

        if (applied)
        {
            _scopedBands = scoped;
        }

        foreach (var style in incoming)
        {
            if (_attachedStyles == null || !_attachedStyles.Contains(style))
            {
                AttachStyles(style);
            }
        }

        if (own != null)
        {
            foreach (var style in own)
            {
                if (_attachedStyles == null || !_attachedStyles.Contains(style))
                {
                    AttachStyles(style);
                }
            }
        }

        AttachScopedStyles();
    }

    /// <summary>A style of a scope over this element stands at the rank the scope gives it; one over the control whose
    /// template this element is part of - a trigger of it setting this part - at the rank it has there.</summary>
    internal override int GetBand(Style style)
    {
        if (style == null)
        {
            return 0;
        }

        if (_scopedBands != null && _scopedBands.TryGetValue(style, out var band))
        {
            return band;
        }

        return TemplatedParent is FundamentalUIComponent host ? host.GetBand(style) : base.GetBand(style);
    }

    private Dictionary<Style, int> GetScopedStyles() =>
        UIAppContext.Current?.ResourceManager is { } manager ? manager.GetScopedStyles(this, out _underScope) : null;

    private bool IsScoped(Style style) => _scopedBands != null && _scopedBands.ContainsKey(style);

    private bool IsScopedStyleKept(Style style, Dictionary<Style, int> scoped) =>
        _scopedBands != null && _scopedBands.TryGetValue(style, out var was)
        && scoped != null && scoped.TryGetValue(style, out var now) && was == now && style.HasBasesFor(this);

    private void AttachScopedStyles()
    {
        if (_scopedBands == null)
        {
            return;
        }

        foreach (var style in _scopedBands.Keys)
        {
            if (_attachedStyles == null || !_attachedStyles.Contains(style))
            {
                AttachStyles(style);
            }
        }
    }

    private void RetakeScopedStyles()
    {
        var scoped = GetScopedStyles();
        if (_scopedBands == null && scoped == null)
        {
            return;
        }

        for (var i = (_attachedStyles?.Count ?? 0) - 1; i >= 0; i--)
        {
            var style = _attachedStyles[i];
            if (IsScoped(style) && !IsScopedStyleKept(style, scoped))
            {
                DetachStyles(style);
            }
        }

        _scopedBands = scoped;
        AttachScopedStyles();
    }

    /// <summary>The scopes over this element's logical subtree changed - it became or stopped being one, or moved under
    /// others: every themed element of the subtree retakes their styles.</summary>
    internal void RestyleScopedSubtree()
    {
        if (logicalChildren == null)
        {
            return;
        }

        for (var i = 0; i < logicalChildren.Count; i++)
        {
            if (logicalChildren[i] is not FundamentalUIComponent child)
            {
                continue;
            }

            if (child.IsStyleApplied)
            {
                child.RetakeScopedStyles();
            }

            child.RestyleScopedSubtree();
        }
    }
    
    public Boolean AllowDrop
    {
        get => GetValue<Boolean>(AllowDropProperty);
        set => SetValue(AllowDropProperty, value);
    }

    /// <summary>The component's classes, which style selectors match: the collection markup, a style or code set, or
    /// else one of the component's own, made when first asked for - a class added to either restyles the component.
    /// </summary>
    public Classes Classes
    {
        get => GetValue<Classes>(ClassesProperty) ?? OwnClasses();
        set => SetValue(ClassesProperty, value);
    }

    /// <summary>Adds to the component's classes those <paramref name="giver"/> - a style's or a trigger's setter - gives
    /// and the component does not have. A giver gives once: giving again changes nothing until
    /// <see cref="TakeBackClasses"/>.</summary>
    internal void GiveClasses(object giver, Classes given)
    {
        if (given == null) return;

        _givers ??= new Dictionary<object, Classes>();
        if (!_givers.TryAdd(giver, given)) return;

        foreach (var name in given)
        {
            // Adding a class restyles, and the restyle may take this giver back.
            if (!_givers.ContainsKey(giver)) return;

            var classes = Classes;
            if (classes.Contains(name)) continue;

            (_givenClasses ??= new HashSet<string>()).Add(name);
            classes.Add(name);
        }
    }

    /// <summary>Takes back what <paramref name="giver"/> gave: a class goes with the last giver of it, and a class the
    /// component had itself stays.</summary>
    internal void TakeBackClasses(object giver)
    {
        if (_givers == null || !_givers.Remove(giver, out var given)) return;

        foreach (var name in given)
        {
            if (_givenClasses == null || !_givenClasses.Contains(name) || IsGiven(name)) continue;

            _givenClasses.Remove(name);
            Classes.Remove(name);
        }
    }

    private bool IsGiven(string name)
    {
        foreach (var given in _givers.Values)
        {
            if (given.Contains(name)) return true;
        }

        return false;
    }

    private void CarryGivenClasses(Classes from, Classes to)
    {
        if (_givenClasses is not { Count: > 0 }) return;

        _givenClasses.RemoveWhere(to.Contains);
        foreach (var name in _givenClasses)
        {
            from?.Remove(name);
        }

        foreach (var name in _givenClasses)
        {
            to.Add(name);
        }
    }

    // The component's own classes, where none are set: held apart from the property's values - asking for them sets
    // nothing and reports no change, and no value set over them takes them away - made once, whichever thread asks.
    private Classes OwnClasses()
    {
        if (_ownClasses is { } own)
        {
            return own;
        }

        var made = new Classes();
        made.CollectionChanged += ClassesCollectionChanged;
        if (Interlocked.CompareExchange(ref _ownClasses, made, null) is { } first)
        {
            made.CollectionChanged -= ClassesCollectionChanged;
            return first;
        }

        return made;
    }

    // The classes in force: those set, else the component's own.
    private Classes ClassesInForce => GetValue<Classes>(ClassesProperty) ?? _ownClasses;

    public object DataContext
    {
        get => GetValue(DataContextProperty);
        set => SetValue(DataContextProperty, value);
    }

    private bool _viewModelApplied;

    /// <summary>
    /// The view-model type declared in markup via <c>x:ViewModel</c>. Generated code-behind overrides this to return
    /// the authored type; the default is null. It is pure metadata - the control does NOT hold a container. When the
    /// element becomes live (attached to the tree / window initialized) the framework resolves an instance from the
    /// app's dependency resolver and assigns it as <see cref="DataContext"/> (see <see cref="ApplyViewModel"/>).
    /// </summary>
    public virtual Type ViewModelType => null;

    /// <summary>Whether the designer may build <see cref="ViewModelType"/> (<c>x:CreateInDesignTime="True"</c>, generated
    /// code-behind overriding it). A preview runs the view-model's code - the network, files, data - so only a view that
    /// says it is safe gets one; the rest preview as layout without data.</summary>
    public virtual bool CreateViewModelInDesign => false;

    /// <summary>What <c>x:KeepAlive</c> declared in markup, generated code-behind overriding it the way it overrides
    /// <see cref="ViewModelType"/>. Pure metadata again: the view states what it wants, and whoever navigates away from
    /// it - not the view itself - decides to park it instead of dropping it.</summary>
    public virtual NavigationCacheMode KeepAlive => NavigationCacheMode.Disabled;

    /// <summary>Resolves <see cref="ViewModelType"/> from the application's resolver as the DataContext, once and only if
    /// none was set explicitly and the one it inherits is not already of that type - a view nested in a view of the same
    /// view model shares it. No-op without a resolver.</summary>
    protected void ApplyViewModel()
    {
        if (_viewModelApplied) return;

        var viewModelType = ViewModelType;
        if (viewModelType == null) return;

        // The designer runs only what the view declared safe to run.
        if (Design.IsDesignMode && !CreateViewModelInDesign)
        {
            _viewModelApplied = true;
            return;
        }

        if (HasExplicitValue(DataContextProperty) || viewModelType.IsInstanceOfType(DataContext))
        {
            _viewModelApplied = true;   // caller already provided a DataContext; don't override it
            return;
        }

        var context = UIAppContext.Current?.UIContext;
        if (context == null) return;    // app context not ready yet; a later attach will retry

        try
        {
            DataContext = context.Resolve(viewModelType);
        }
        catch (Exception e) when (Design.IsDesignMode)
        {
            // A view model that fails in the previewer leaves its view without data instead of taking the whole
            // preview down.
            Serilog.Log.Logger.Warning("Design time: {ViewModel} could not be created for {View}: {Reason}",
                viewModelType.Name, GetType().Name, e.Message);
        }

        _viewModelApplied = true;
    }

    public string Id
    {
        get => GetValue<string>(IdProperty);
        set => SetValue(IdProperty, value);
    }

    public Classes ClassNames => _classNames ??= new Classes();

    /// <summary>Whether this component has any class names, WITHOUT materializing the collection. Style matching and the
    /// theme cache ask this per component, and for most of them the answer is no.</summary>
    public bool HasClassNames => _classNames is { Count: > 0 };

    public StylesCollection Styles
    {
        get
        {
            var styles = GetValue<StylesCollection>(StylesProperty);
            if (styles == null)
            {
                styles = new StylesCollection();
                styles.CollectionChanged += StylesOnCollectionChanged;
                SetReadOnlyValue(StylesProperty, styles);
            }
            return styles;
        }
    }

    /// <summary>The local styles WITHOUT materializing them - null when none were ever added.</summary>
    private StylesCollection StylesOrNull => GetValue<StylesCollection>(StylesProperty);
    
    public bool IsStyleApplied { get; private set; }

    /// <summary>Where this element stands between being built and being released - see <see cref="VisualLifecycle"/>.
    /// Set by whoever performs the transition, which is the only place that knows: "out of the tree" cannot tell a
    /// destroyed part from one merely moving into the new template, from one parked to come back, from a pooled item
    /// container - and judging by that left the toolbar and the tab strip wearing the old theme.</summary>
    public VisualLifecycle Lifecycle { get; private set; } = VisualLifecycle.Live;

    /// <summary>Destroyed for good - the one state in which what holds this element may let go of it. DERIVED from
    /// <see cref="Lifecycle"/> rather than stored: as a stored flag it was only ever set, so a parked keep-alive view
    /// came back still answering "destroyed" and was released under the user.</summary>
    public bool IsDiscarded => Lifecycle == VisualLifecycle.Discarded;

    /// <summary>Which batch of <see cref="DiscardedVisuals"/> released this element, counted as
    /// <see cref="DiscardedVisuals.ReleasedBatches"/> counts them; 0 while it is not released. A released element is
    /// final - nothing brings it back - while a discarded one not yet released may still return to the tree.</summary>
    public long ReleasedInBatch { get; private set; }

    /// <summary>When this element was discarded, counted as <see cref="DiscardedVisuals.Discards"/> counts them; 0 while
    /// it is not.</summary>
    public long DiscardedAt { get; private set; }

    /// <summary>Deliberately out of the tree and coming back - parked, or waiting in a container pool. Not dead, and
    /// nothing about it may be released.</summary>
    public bool IsAwaitingReturn => Lifecycle is VisualLifecycle.Parked or VisualLifecycle.Recycled;

    /// <summary>A teardown has STARTED on this element. It may still be taking part in the rebuild replacing it, so
    /// nothing may be released yet - that is what separates this from <see cref="VisualLifecycle.Discarded"/>.</summary>
    public void MarkDetaching()
    {
        if (Lifecycle == VisualLifecycle.Live) Lifecycle = VisualLifecycle.Detaching;
    }

    /// <summary>Parked: out of the tree on purpose, returning through the same host (<c>x:KeepAlive</c>).</summary>
    public void MarkParked()
    {
        if (Lifecycle != VisualLifecycle.Discarded) Lifecycle = VisualLifecycle.Parked;
    }

    /// <summary>Pooled by an item container generator, to be re-bound to another item.</summary>
    public void MarkRecycled()
    {
        if (Lifecycle != VisualLifecycle.Discarded) Lifecycle = VisualLifecycle.Recycled;
    }

    /// <summary>Marks the element live again on (re)entering the visual tree. Discarded is final once released; one
    /// back in the tree before its release came back - content a panel let go of and another took up, a docking pane's
    /// body moving between panels.</summary>
    public void Revive()
    {
        if (Lifecycle == VisualLifecycle.Discarded && _released) return;

        Lifecycle = VisualLifecycle.Live;
        DiscardedAt = 0;
    }

    private bool _released;   // the queue has let go of what held it: its bindings are closed

    /// <summary>Which template BUILT this element, by that result's id. TemplatedParent cannot answer it: an
    /// ItemsPanelTemplate stamps the same templated parent on the items panel it makes, so a control's teardown would
    /// take the presenter's live panel for one of its own parts - and did, marking a live panel discarded.</summary>
    public Guid OwningTemplateId { get; internal set; }

    /// <summary>The element a style's <c>x:Shared="False"</c> setter built this one for, as its own: a value no other
    /// element shares, so it goes with that element - where a value a style hands out to many does not.</summary>
    public IAdamantiumComponent MadeFor { get; internal set; }

    public void MarkDiscarded()
    {
        if (IsDiscarded || IsAwaitingReturn) return;

        DiscardedAt = DiscardedVisuals.NextDiscard();
        Lifecycle = VisualLifecycle.Discarded;

        // Release is queued for idle time rather than done inside the frame; anything that comes back meanwhile is
        // skipped.
        DiscardedVisuals.Enqueue(this);
    }

    /// <summary>Run the release for this element, from the queue drain. Re-reads the state first: between being queued
    /// and being reached it may have come back, and the whole point of draining late is to let it.</summary>
    internal void ReleaseFromQueue(long batch)
    {
        if (Lifecycle != VisualLifecycle.Discarded) return;
        _released = true;
        ReleasedInBatch = batch;

        // Read before the element's own release, which may take it out of its parent.
        var parent = (this as IUIComponent)?.VisualParent as FundamentalUIComponent;
        OnDiscarded();
        parent?.OnVisualChildReleased(this);
    }

    /// <summary>A child of this element has been released for good while still its child. For an element that names a
    /// child in a field of its own as well as among its visual children - the field would otherwise be the last thing
    /// holding the child, and nothing else knows to clear it.</summary>
    protected internal virtual void OnVisualChildReleased(FundamentalUIComponent child)
    {
    }

    /// <summary>Listens to <paramref name="source"/> under <paramref name="key"/>, letting go of whatever was followed under
    /// that key first; a null source only lets go. Everything followed is let go of when this element is discarded, so a
    /// control following something that outlives it - a view model's collection - needs nothing else.</summary>
    protected internal void Follow(object key, INotifyCollectionChanged source, NotifyCollectionChangedEventHandler handler)
    {
        if (source == null)
        {
            Follow(key, null);
            return;
        }

        source.CollectionChanged += handler;
        Follow(key, () => source.CollectionChanged -= handler);
    }

    /// <inheritdoc cref="Follow(object, INotifyCollectionChanged, NotifyCollectionChangedEventHandler)"/>
    protected internal void Follow(object key, System.ComponentModel.INotifyPropertyChanged source,
        System.ComponentModel.PropertyChangedEventHandler handler)
    {
        if (source == null)
        {
            Follow(key, null);
            return;
        }

        source.PropertyChanged += handler;
        Follow(key, () => source.PropertyChanged -= handler);
    }

    /// <summary>Remembers how to let go of something this element already listens to, under <paramref name="key"/>: what
    /// was remembered under that key is let go of now, and <paramref name="letGo"/> runs when this element is discarded.
    /// For subscriptions the typed overloads cannot express (an event of the application's own type).</summary>
    protected internal void Follow(object key, Action letGo)
    {
        if (_follows != null && _follows.Remove(key, out var previous))
        {
            previous();
        }

        if (letGo == null)
        {
            return;
        }

        _follows ??= new Dictionary<object, Action>();
        _follows[key] = letGo;
    }

    private void LetGoOfFollowed()
    {
        var follows = _follows;
        if (follows == null)
        {
            return;
        }

        _follows = null;
        foreach (var letGo in follows.Values)
        {
            letGo();
        }
    }

    /// <summary>This element has been destroyed - let go of anything OUTSIDE it that would otherwise keep it. Overridden
    /// by whoever subscribes to something longer-lived than itself: a control bound to a view model's collection is the
    /// case that made this necessary - the subscription is undone only when the SOURCE is replaced, which never happens
    /// to something discarded, so the collection went on holding the control for the life of the application.</summary>
    protected virtual void OnDiscarded()
    {
        // Close this element's bindings: a longer-lived source would otherwise keep the destroyed element and its subtree
        // alive.
        var bindings = Data.BindingEngine.GetBindings(this);
        foreach (var binding in bindings) binding.CloseConnection();
        Resources.ObservableResource.CloseAll(this);
        LetGoOfFollowed();
        ReleaseRenderAttachments();

        if (GetValue(Input.CommandManager.InputBindingsProperty) is Input.KeyBindingCollection keys && keys.Count > 0)
        {
            foreach (var key in keys)
            {
                foreach (var binding in Data.BindingEngine.GetBindings(key))
                    binding.CloseConnection();
                Resources.ObservableResource.CloseAll(key);
            }

            keys.Clear();
        }

        // ...and the BEHAVIORS, which carry bindings of their own. A binding is keyed by its TARGET, and a behavior is
        // not a component, so the sweep above cannot see one: a DragSourceBehavior's {Ancestor} binding stayed open, its
        // source (a live ListBox) went on holding the expression, and the expression held the behavior's element and
        // everything under it. Clearing the collection detaches each one through the path that already exists.
        var behaviors = GetValue<Collections.BehaviorCollection>(BehaviorsProperty);
        if (behaviors == null || behaviors.Count == 0) return;

        foreach (var behavior in behaviors)
            foreach (var binding in Data.BindingEngine.GetBindings(behavior))
                binding.CloseConnection();

        behaviors.Clear();
    }

    public void AttachStyles(params ReadOnlySpan<Style> styles)
    {
        foreach (var style in styles)
        {
            // A style giving classes restyles while it attaches; the restyle must not attach it a second time.
            if (_attaching != null && _attaching.Contains(style))
            {
                continue;
            }

            (_attaching ??= new List<Style>()).Add(style);
            bool attached;
            try
            {
                attached = style.TryAttach(this);
            }
            finally
            {
                _attaching.Remove(style);
            }

            if (!attached)
            {
                continue;
            }

            // Track so DetachStyles can undo them (re-theming detaches the previously-applied set first - see
            // ApplyCurrentTheme). Guard against duplicates so a re-attach doesn't record the same style twice.
            _attachedStyles ??= new StylesCollection();
            if (!_attachedStyles.Contains(style))
            {
                _attachedStyles.Add(style);
            }
        }
    }

    public void DetachStyles()
    {
        if (_attachedStyles == null)
        {
            return;   // nothing was ever attached
        }

        foreach (var style in _attachedStyles)
        {
            style.Detach(this);
        }
        _attachedStyles.Clear();
    }

    public void DetachStyles(params ReadOnlySpan<Style> styles)
    {
        foreach (var style in styles)
        {
            style.Detach(this);
            _attachedStyles?.Remove(style);
        }
    }

    public IFundamentalUIComponent LogicalParent => parent;
    
    private IAdamantiumComponent _templatedParent;

    public IAdamantiumComponent TemplatedParent
    {
        get => _templatedParent;
        internal set
        {
            if (ReferenceEquals(_templatedParent, value)) return;

            _templatedParent = value;
            if (IsStyleApplied)
            {
                RetakeScopedStyles();
            }

            TemplatedParentChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The template this element is part of was stamped onto its control, or taken off it. A part's bindings
    /// are made before the stamping, so one that reads the control waits for this.</summary>
    internal event EventHandler TemplatedParentChanged;

    public void RemoveBinding(string property) => RemoveBinding(GetProperty(property));

    public void RemoveBinding(AdamantiumProperty property) => BindingEngine.ClearBinding(this, property);

    public event AdamantiumPropertyChangedEventHandler DataContextChanged;
    
    public IReadOnlyCollection<IFundamentalUIComponent> LogicalChildren => LogicalChildrenCollection.AsReadOnly();
    
    protected TrackingCollection<IFundamentalUIComponent> LogicalChildrenCollection
    {
        get
        {
            if (logicalChildren == null)
            {
                var list = new TrackingCollection<IFundamentalUIComponent>();
                LogicalChildrenCollection = list;
            }
            return logicalChildren;
        }
        set
        {
            if (value == null)
            {
                throw new ArgumentNullException(nameof(value));
            }
            if (logicalChildren != value && logicalChildren != null)
            {
                logicalChildren.CollectionChanged -= LogicalChildrenCollectionChanged;
            }

            logicalChildren = value;
            logicalChildren.CollectionChanged += LogicalChildrenCollectionChanged;
        }

    }
    
    public String Name
    {
        get => GetValue<String>(NameProperty);
        set => SetValue(NameProperty, value);
    }

    /// <summary>Where this element is shown while another holds it: a presenter showing a control's content, a list's
    /// panel showing its containers. It inherits values from there; null while shown by what holds it.</summary>
    internal AdamantiumComponent ShownIn { get; private set; }

    /// <summary>Shows this element in <paramref name="host"/> without taking it from what holds it, or - null - takes
    /// that back, and it inherits from its holder again.</summary>
    internal void ShowIn(AdamantiumComponent host)
    {
        ShownIn = host;
        InheritanceParent = host ?? LogicalParent as AdamantiumComponent;
    }

    /// <summary>Called when <paramref name="property"/>, which holds an element, changes: lets <paramref name="oldValue"/>
    /// go and takes <paramref name="newValue"/> as a logical child. A value handed down by a template binding or a binding
    /// that something else holds already stays where it is: a part of a template does not take a page's content from its
    /// control.</summary>
    protected void ChangeLogicalChild(AdamantiumProperty property, object oldValue, object newValue)
    {
        if (oldValue is FundamentalUIComponent old && ReferenceEquals(old.LogicalParent, this))
        {
            RemoveLogicalChild(old);
        }

        if (newValue is not FundamentalUIComponent element || IsDiscarded || ReferenceEquals(element.LogicalParent, this))
        {
            return;
        }

        if (GetValueSource(property) is ValuePriority.Template or ValuePriority.Binding && element.LogicalParent != null)
        {
            return;
        }

        AddLogicalChild(element);
    }

    public void AddLogicalChild(IFundamentalUIComponent child)
    {
        LogicalChildrenCollection.Add(child);
    }
    
    public void RemoveLogicalChild(IFundamentalUIComponent child)
    {
        LogicalChildrenCollection.Remove(child);
    }
    
    private void LogicalChildrenCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                SetLogicalParent(e.NewItems.Cast<FundamentalUIComponent>());
                break;

            case NotifyCollectionChangedAction.Remove:
                ClearLogicalParent(e.OldItems.Cast<FundamentalUIComponent>());
                break;

            case NotifyCollectionChangedAction.Replace:
                ClearLogicalParent(e.OldItems.Cast<FundamentalUIComponent>());
                SetLogicalParent(e.NewItems.Cast<FundamentalUIComponent>());
                break;

            case NotifyCollectionChangedAction.Reset:
                throw new NotSupportedException("Reset should not be signaled on LogicalChildren collection");
        }
    }

    private void SetLogicalParent(IEnumerable<FundamentalUIComponent> children)
    {
        foreach (var element in children)
        {
            element.SetParent(this);
        }
    }

    private void ClearLogicalParent(IEnumerable<FundamentalUIComponent> children)
    {
        foreach (var element in children)
        {
            if (element.LogicalParent == this)
            {
                element.SetParent(null);
            }
        }
    }

    /// <summary>
    /// Sets the control's logical parent.
    /// </summary>
    /// <param name="logicalParent">The parent.</param>
    private void SetParent(IFundamentalUIComponent logicalParent)
    {
        var old = LogicalParent;

        if (logicalParent != old)
        {
            // Leaving from under what a style names as an ancestor: what is under this element no longer stands there.
            var leavesAnAncestor = old != null && HasChildren && ThemeContext.For(this)?.NamesAnAncestorAtOrAbove(old) == true;
            if (old != null && logicalParent != null)
            {
                // A moved element (a re-theme re-homing content): detach from the old parent instead of throwing, and null
                // the local so detach is not raised twice.
                old.RemoveLogicalChild(this);
                old = null;
            }

            if (ReferenceEquals(logicalParent, ShownIn)) ShownIn = null;

            parent = logicalParent;
            // Wire value inheritance (DataContext and any other Inherits property) to the new logical parent; null on
            // detach. This is what carries a window's DataContext down to its children so their {Binding}s resolve.
            InheritanceParent = ShownIn ?? logicalParent as AdamantiumComponent;

            //var root = FindStyleRoot(old);

            if (old != null)
            {
                RaiseDetachedFromLogicalTree(new LogicalTreeAttachmentEventArgs(LogicalParent));
            }

            if (parent == null && leavesAnAncestor)
            {
                InvalidateChildrenStyles([this]);
            }

            if (parent != null)
            {
                var wasUnderScope = _underScope;
                var missedASwap = _styledInThemeVersion != ThemeManager.Version;
                ApplyCurrentTheme();
                // Built before it was put here, what is under it took its styles without the ancestors it now has - or
                // keeps ones of the ancestors it left: a style that names one may hold for it now, or no longer.
                if (missedASwap || leavesAnAncestor
                    || HasChildren && ThemeContext.For(this)?.NamesAnAncestorAtOrAbove(parent) == true)
                {
                    InvalidateChildrenStyles([this]);
                }

                if (wasUnderScope || _underScope)
                {
                    RestyleScopedSubtree();
                }

                RaiseAttachedToLogicalTree(new LogicalTreeAttachmentEventArgs(parent));
            }
        }
    }

    /// <summary>Marks this element unstyled when it was built or styled before the theme in force came in: out of every
    /// window then - the tooltip card between tips, a popup made in code - it missed the re-theming walk. What only its
    /// logical tree reaches - a text's inlines - has no visual attach to come back by, and is restyled here.</summary>
    internal void MarkStaleIfItMissedASwap()
    {
        if (_styledInThemeVersion == ThemeManager.Version)
        {
            return;
        }

        IsStyleApplied = false;
        if (logicalChildren == null)
        {
            return;
        }

        HashSet<IFundamentalUIComponent> visited = null;
        foreach (var child in logicalChildren)
        {
            if (child is FundamentalUIComponent logicalOnly and not IUIComponent)
            {
                logicalOnly.InvalidateStylesCore(visited ??= []);
            }
        }
    }

    /// <summary>Themes this control via <see cref="ApplyCurrentThemeCore"/>. A failure is logged at Error and leaves this
    /// control as is, so one bad template cannot abort the rest of the theme walk.</summary>
    public void ApplyCurrentTheme()
    {
        _styledInThemeVersion = ThemeManager.Version;
        try
        {
            ApplyCurrentThemeCore();
        }
        catch (Exception e)
        {
            // Marked applied even though it failed: the cause is a fixed defect in markup, so a retry would fail
            // identically - and LayoutManager re-themes anything still unapplied on EVERY pass, which would turn one
            // bad attribute into an exception per frame and a log nobody can read.
            IsStyleApplied = true;
            Serilog.Log.Logger.Error(e,
                "Applying the theme to {ControlType} failed; this control keeps its previous look. The rest of the theme is unaffected.",
                GetType().FullName);
        }
    }

    protected virtual void ApplyCurrentThemeCore()
    {
        if (UIAppContext.Current == null)
            return;

        // Detach only styles that are leaving, so staying setters never flicker to default and back; leavers go first,
        // since marker setters are undone by property alone.
        var incoming = ThemeContext.For(this)?.FindStylesForComponent(this);
        var own = StylesOrNull;   // not Styles: a component with no local styles must not grow one to be re-themed
        var scoped = GetScopedStyles();

        // BACKWARDS by index rather than over a ToArray() copy: DetachStyles removes from this very collection, so a
        // forward walk would skip entries - which is what the copy was there to avoid, at the price of an array per
        // component per re-theme. Going backwards, a removal only shifts what has already been visited.
        for (var i = (_attachedStyles?.Count ?? 0) - 1; i >= 0; i--)
        {
            var style = _attachedStyles[i];
            if (incoming != null && Array.IndexOf(incoming, style) >= 0)
            {
                continue;
            }

            if (own != null && own.Contains(style) && style.Selector.Match(this) && style.HasBasesFor(this))
            {
                continue;   // an author's own style that still matches stays; re-applied below
            }

            if (IsScopedStyleKept(style, scoped))
            {
                continue;
            }

            DetachStyles(style);
        }

        _scopedBands = scoped;

        UIAppContext.Current.UIContext.ThemeEngine.ApplyCurrentTheme(this);
        UIAppContext.Current.UIContext.ThemeEngine.ApplyExternalStyles(this, own == null ? default : own.AsSpan());
        AttachScopedStyles();

        IsStyleApplied = true;

        // Classes given while being styled match the theme's and the scopes' styles only now they are known.
        if (_restyleWhenStyled)
        {
            _restyleWhenStyled = false;
            RestyleForClasses();
        }
    }
    
    public void InvalidateStyles()
    {
        if (UIAppContext.Current == null)
            return;

        InvalidateStylesCore([]);
    }

    // A node can be reached by BOTH the logical and the visual walk below (content is usually a child in both trees), so
    // recurse through a shared visited-set to keep the combined traversal linear instead of exponential in tree depth.
    private void InvalidateStylesCore(HashSet<IFundamentalUIComponent> visited)
    {
        if (!visited.Add(this)) return;

        IsStyleApplied = false;

        // Register for re-theming on the next layout pass instead of relying on a per-frame full-tree walk to notice
        // the cleared flag. The style queue is drained at the START of the pass, BEFORE measure, because applying a
        // theme can swap a control's Template - changing the very subtree that then gets measured. (Attaching a node to
        // the tree still applies its theme synchronously; this queue path covers a bulk re-theme, e.g. a theme swap.)
        if (this is IUIComponent component)
        {
            LayoutManager.For(component).InvalidateStyle(component);
        }
        else
        {
            ApplyCurrentTheme();
        }

        InvalidateChildrenStyles(visited);
    }

    public void UpdateLanguage()
    {
        // Made after the language came in, nothing in it is behind: what was made before and put in since read it on attach.
        if (MissedALanguage)
        {
            UpdateLanguageCore([]);
        }
    }

    private void UpdateLanguageCore(HashSet<IFundamentalUIComponent> visited)
    {
        if (!visited.Add(this)) return;

        if (MissedALanguage && this is IUIComponent component)
        {
            LayoutManager.For(component).InvalidateLanguage(component);
        }

        foreach (var child in LogicalChildrenCollection)
        {
            (child as FundamentalUIComponent)?.UpdateLanguageCore(visited);
        }

        if (this is IUIComponent visual)
        {
            foreach (var child in visual.VisualChildren)
            {
                (child as FundamentalUIComponent)?.UpdateLanguageCore(visited);
            }
        }
    }

    /// <summary>The language this element's text is in: the application's, unless the element says otherwise.</summary>
    protected virtual string TextLanguage => Adamantium.Localization.Languages.Current;

    /// <summary>Whether the language this element's text is in changed since it last read it.</summary>
    internal bool MissedALanguage => _readInLanguage != TextLanguage;

    internal void ReadLanguage()
    {
        var now = TextLanguage;
        if (_readInLanguage == now) return;
        var previous = _readInLanguage;
        _readInLanguage = now;
        OnLanguageChanged(previous);
    }

    /// <summary>The language this element's text is in has changed - the application's or its own - read on the next
    /// layout pass. A control that writes words, numbers or dates of its own writes them again here;
    /// <paramref name="previous"/> is the language it wrote them in.</summary>
    protected virtual void OnLanguageChanged(string previous)
    {
    }

    private bool HasChildren => LogicalChildrenCollection.Count > 0 || this is IUIComponent { VisualChildren.Count: > 0 };

    private void InvalidateChildrenStyles(HashSet<IFundamentalUIComponent> visited)
    {
        foreach (var child in LogicalChildrenCollection)
        {
            (child as FundamentalUIComponent)?.InvalidateStylesCore(visited);
        }

        // Walk visual children too: template parts are visual-only, and a logical walk would leave them on the old theme.
        if (this is IUIComponent visual)
        {
            foreach (var child in visual.VisualChildren)
            {
                (child as FundamentalUIComponent)?.InvalidateStylesCore(visited);
            }
        }
    }

    // Carries the logical attach down the grafted subtree, as the visual side does, so logical {Ancestor} lookups inside
    // it re-resolve.
    private void RaiseAttachedToLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        OnAttachedToLogicalTree(e);
        foreach (var child in LogicalChildrenCollection)
        {
            (child as FundamentalUIComponent)?.RaiseAttachedToLogicalTree(e);
        }
    }

    private void RaiseDetachedFromLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        OnDetachedFromLogicalTree(e);
        foreach (var child in LogicalChildrenCollection)
        {
            (child as FundamentalUIComponent)?.RaiseDetachedFromLogicalTree(e);
        }
    }

    /// <summary>Tells <paramref name="root"/>, the root of a control template this element just took or let go, that it
    /// joined or left the logical chain through this element: it has no logical parent, and joins through its templated
    /// parent - what its parts hold, taken while the template was built, finds its ancestors only then.</summary>
    internal void TemplateRootChanged(IFundamentalUIComponent root, bool joined)
    {
        if (root is not FundamentalUIComponent part) return;

        var args = new LogicalTreeAttachmentEventArgs(this);
        if (joined) part.RaiseAttachedToLogicalTree(args);
        else part.RaiseDetachedFromLogicalTree(args);

        // Its parts took their styles while the template was built, with nothing above them: a style that names what
        // stands above this element may hold for them now, or no longer.
        if (ThemeContext.For(part)?.NamesAnAncestorAtOrAbove(this) == true)
        {
            part.InvalidateStylesCore([]);
        }
    }

    protected virtual void OnAttachedToLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        // A nested view (created via 'new' by its parent's generated code) declares its view-model with x:ViewModel;
        // resolve it now that the element is part of a live tree and the app context is reachable.
        ApplyViewModel();
        ApplyTriggers();
        // Raise the public event so consumers can react to LOGICAL attach - the hook a non-visual element (which never
        // enters the visual tree, so AttachedToVisualTreeEvent never fires for it) uses to tree-scope its resources.
        AttachedToLogicalTree?.Invoke(this, e);
    }

    protected virtual void OnDetachedFromLogicalTree(LogicalTreeAttachmentEventArgs e)
    {
        DeactivateTriggers();
        DetachedFromLogicalTree?.Invoke(this, e);
    }

    // Logical (control-level) triggers: activated against the control itself (StyleTriggerExecutionContext = self scope),
    // not template parts. Idempotent - skipped if already applied (e.g. a re-attach without an intervening detach).
    private void ApplyTriggers()
    {
        // TriggersOrNull, not Triggers: this runs on every attach for every node, and the property MATERIALIZES.
        var triggers = TriggersOrNull;
        if (_triggerActivators != null || triggers == null || triggers.Count == 0)
            return;

        // The theme in force HERE, not the application's: a trigger inside a themed scope resolves its {ThemeResource}
        // values against that scope, like everything else in the subtree.
        var theme = Resources.ThemeContext.For(this);
        _triggerActivators = new List<ITriggerActivator>();
        foreach (var trigger in triggers)
        {
            _triggerActivators.Add(trigger.Apply(new StyleTriggerExecutionContext(this, theme)));
        }
    }

    /// <summary>The component left the visual tree: stop what its triggers left RUNNING, without forgetting their state.
    /// A page navigated away used to keep its loading pulses ticking for the rest of the session, and every frame paid
    /// for all of them (measured: 25 orphans off one page, render rate a quarter of what it was).</summary>
    protected void SuspendTriggerActions()
    {
        if (_triggerActivators != null)
            foreach (var activator in _triggerActivators)
                activator?.SuspendActions();

        Style.SuspendActivators(this);
    }

    /// <summary>...and it is back: re-run what suspending stopped, where the condition still holds.</summary>
    protected void ResumeTriggerActions()
    {
        if (_triggerActivators != null)
            foreach (var activator in _triggerActivators)
                activator?.ResumeActions();

        Style.ResumeActivators(this);
    }

    private void DeactivateTriggers()
    {
        if (_triggerActivators == null)
            return;

        foreach (var activator in _triggerActivators)
            activator.Deactivate();
        _triggerActivators = null;
    }

    // Re-wire the trigger activators that may reach template parts after this control's template changed - both its own
    // element triggers and any style triggers attached to it. Each undoes what it applied to the OLD parts (and its
    // subscriptions) and re-evaluates against the new template, so a runtime template swap never leaks the old parts or
    // leaves stale trigger values behind. No-op in the common case (no triggers, or nothing currently applied).
    protected void ReevaluateTriggersForTemplateChange()
    {
        if (_triggerActivators != null)
        {
            foreach (var activator in _triggerActivators)
            {
                // Only re-point triggers that reach the (now-swapped) template parts. One that touches only the host's
                // own properties is template-independent; re-pointing it is needless and, for a setter on Template
                // itself, would re-swap the template and recurse.
                if (activator is not { TargetsTemplateParts: true }) continue;
                activator.Deactivate();
                activator.Activate();
            }
        }

        Style.ReevaluateActivators(this);
    }

    /// <summary>
    /// Raised when the control is attached to a rooted logical tree.
    /// </summary>
    public event EventHandler<LogicalTreeAttachmentEventArgs> AttachedToLogicalTree;

    /// <summary>
    /// Raised when the control is detached from a rooted logical tree.
    /// </summary>
    public event EventHandler<LogicalTreeAttachmentEventArgs> DetachedFromLogicalTree;

    public void VerifyAccess()
    {
        UIAppContext.Current.Dispatcher.VerifyAccess();
    }

    public bool CheckAccess() => UIAppContext.Current.Dispatcher.CheckAccess();
}
