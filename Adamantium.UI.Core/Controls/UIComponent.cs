using System.Collections.Specialized;
using Adamantium.Core.Collections;
using Adamantium.Core.Shared.Fonts;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Graphics;
using Adamantium.Fonts;
using Adamantium.Graphics.Fonts;
using Adamantium.UI.Core.Input;
using Adamantium.Localization;
using Adamantium.UI.Core.Media;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Controls.Base;

public class UIComponent : FundamentalUIComponent, IUIComponent
{
    private Size<double> renderSize;
    private AutomationPeer _automationPeer;
    private bool _automationPeerMade;

    protected bool sizeChanged;
    protected Size<double> previousRenderSize;

    #region Adamantium properties
    
    public static readonly AdamantiumProperty RenderTransformProperty =
        // AffectsRender so ASSIGNING a new RenderTransform re-renders + bumps the render revision (a non-animated
        // transform change must not be skipped by the clean-frame fast path). An ANIMATED transform mutates the same
        // Transform object's inner values without re-assigning this property, so it is covered separately by the render
        // cache's "no active animation" guard instead.
        AdamantiumProperty.Register(nameof(RenderTransform), typeof(Transform), typeof(UIComponent),
            new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, OnRenderTransformChanged));

    // Tell the transform WHO it moves: a transform tick on a MOTION-NODE owner then marks only that node (one table-slot
    // matrix rewrite + replay - the O(1) tilt/flip path) instead of the global re-bake-everything transform flag.
    private static void OnRenderTransformChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is not UIComponent owner) return;
        if (e.OldValue is Transform old && ReferenceEquals(old.Owner, owner)) old.Owner = null;
        if (e.NewValue is Transform t) t.Owner = owner;
        // Resolved value, not e.NewValue (a trigger exit writes UnsetValue) - same rule as OnZIndexChanged.
        owner._renderTransform = owner.GetValue<Transform>(RenderTransformProperty);
    }

    // Same wiring for a LayoutTransform, PLUS mark it as one: a value change on it must re-run the owner's layout (it
    // reshapes the footprint), not just the render - see Transform.UpdateTransform.
    private static void OnLayoutTransformChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is not UIComponent owner) return;
        if (e.OldValue is Transform old && ReferenceEquals(old.Owner, owner)) { old.Owner = null; old.IsLayoutTransform = false; }
        if (e.NewValue is Transform t) { t.Owner = owner; t.IsLayoutTransform = true; }
        owner._layoutTransform = owner.GetValue<Transform>(LayoutTransformProperty);
    }

    public static readonly AdamantiumProperty LayoutTransformProperty =
        AdamantiumProperty.Register(nameof(LayoutTransform), typeof(Transform), typeof(UIComponent),
            new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsArrange, OnLayoutTransformChanged));

    // Paint/hit-test order among siblings: higher ZIndex is drawn later (on top) and hit first. AffectsRender because a
    // change re-orders how the parent composites its children (the render walk re-sorts siblings by ZIndex, mirroring the
    // hit-test's ZSort). Default 0 keeps natural document order.
    public static readonly AdamantiumProperty ZIndexProperty = AdamantiumProperty.Register(nameof(ZIndex),
        typeof(Int32), typeof(UIComponent), new PropertyMetadata(0, PropertyMetadataOptions.AffectsRender, OnZIndexChanged));

    // AffectsRender re-renders this element and nothing else, but a ZIndex change moves it in the paint ORDER - and the
    // retained order hands out a rank ONCE, at placement. Announced as its own fact, the way the clip is.
    private static void OnZIndexChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        // Resolved value, not e.NewValue (a trigger exit writes UnsetValue). See OnVisibilityChanged.
        if (d is not UIComponent component) return;

        component._zIndex = component.GetValue<int>(ZIndexProperty);
        VisualTreeNotifications.RaiseZOrderChanged(component);
    }

    /// <summary>Whether shapes are drawn with analytic anti-aliasing. Turn it off for pixel-aligned rectangles that abut, whose
    /// half-covered edges would leave a dark hairline down the join.</summary>
    public static readonly AdamantiumProperty UseAnalyticAAProperty = AdamantiumProperty.Register(nameof(UseAnalyticAA),
        typeof(Boolean), typeof(UIComponent), new PropertyMetadata(true, PropertyMetadataOptions.AffectsRender));

    public Boolean UseAnalyticAA
    {
        get => GetValue<Boolean>(UseAnalyticAAProperty);
        set => SetValue(UseAnalyticAAProperty, value);
    }

    /// <summary>Something changed about how much room this element asks its parent for, in a way no measure of it will
    /// reveal. Overridden where layout lives; a component that is not measured has no parent to tell.</summary>
    internal virtual void NotifyParentOfContributionChange() { }

    public static readonly AdamantiumProperty VisibilityProperty = AdamantiumProperty.Register(nameof(Visibility),
        typeof(Visibility), typeof(UIComponent),
        new PropertyMetadata(Visibility.Visible,
            PropertyMetadataOptions.AffectsMeasure |
            PropertyMetadataOptions.AffectsRender,
            OnVisibilityChanged));

    // Collapsing leaves the paint order, a structural change named for the render cache. An unset old value reads as the
    // default Visible, so a first collapse is still named while the constructor's seed stays a no-op.
    private static void OnVisibilityChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not UIComponent component) return;

        // Resolved value, not e.NewValue: a trigger exit clears its slot with UnsetValue, which is not a Visibility.
        var previous = component._visibility;
        var effective = component.GetValue<Visibility>(VisibilityProperty);
        component._visibility = effective;

        if (previous == effective) return;

        // Hidden <-> Visible keeps the slot, so it is a content change the retained frame patches, not a structural one.
        if (previous != Visibility.Collapsed && effective != Visibility.Collapsed)
            VisualTreeNotifications.RaiseShownOrHidden(component);
        else
            VisualTreeNotifications.RaiseVisibilityChanged(component);

        // Tell the parent directly: a collapsed element's DesiredSize reads zero at once, so the layout pass would see no change.
        component.NotifyParentOfContributionChange();

        if (effective != Visibility.Visible)
        {
            FocusManager.LeaveUnusable(component);
        }
        else if (KeyboardNavigation.GetTakesFocusWhenShown(component))
        {
            KeyboardNavigation.TakeFocusWhenLaidOut(component);
        }

        if (previous == Visibility.Collapsed)
        {
            component.OnUncollapsed();
        }
        else if (effective == Visibility.Collapsed)
        {
            component.OnCollapsed();
        }
    }

    /// <summary>The element stopped being collapsed and takes a place in the layout again.</summary>
    internal virtual void OnUncollapsed() { }

    /// <summary>The element was collapsed: it is not laid out until it is shown again.</summary>
    internal virtual void OnCollapsed() { }
      
    public static readonly AdamantiumProperty IsHitTestVisibleProperty =
        AdamantiumProperty.Register(nameof(IsHitTestVisible),
            typeof(Boolean), typeof(UIComponent), new PropertyMetadata(true));

    // Opt-in clipping of descendants to the bounds, so shadows and AA fringes overflow unless asked. AffectsRender: a
    // toggle changes the scissor every descendant is drawn under.
    public static readonly AdamantiumProperty ClipToBoundsProperty = AdamantiumProperty.Register(nameof(ClipToBounds),
        typeof(Boolean), typeof(UIComponent),
        new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender, OnClipToBoundsChanged));

    // AffectsRender alone only re-renders THIS element, and a clip owner usually draws nothing of its own - so the frame
    // kept the scissors the last walk recorded and the change was invisible until something else forced a re-record.
    // The clip belongs to the whole subtree, so it is announced as its own fact and the renderer treats it as structural.
    private static void OnClipToBoundsChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not UIComponent component) return;
        // Resolved value, not e.NewValue (a trigger exit writes UnsetValue) - same rule as OnZIndexChanged.
        component._clipToBounds = component.GetValue<bool>(ClipToBoundsProperty);
        VisualTreeNotifications.RaiseClipChanged(component);
    }

    public static readonly AdamantiumProperty IsLayerProperty = AdamantiumProperty.Register(nameof(IsLayer),
        typeof(bool), typeof(UIComponent), new PropertyMetadata(false, OnIsLayerChanged));

    private static void OnIsLayerChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not UIComponent component)
        {
            return;
        }

        component._isLayer = component.GetValue<bool>(IsLayerProperty);
        RenderDirty.MarkStructural(component);
    }

    public static readonly AdamantiumProperty DrawingModeProperty = AdamantiumProperty.Register(nameof(DrawingMode),
        typeof(DrawingMode), typeof(UIComponent), new PropertyMetadata(DrawingMode.Vector, OnDrawingModeChanged));

    private static void OnDrawingModeChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not UIComponent component)
        {
            return;
        }

        component._drawingMode = component.GetValue<DrawingMode>(DrawingModeProperty);
        RenderDirty.MarkStructural(component);
    }

    public static readonly AdamantiumProperty RasterTileSizeProperty = AdamantiumProperty.Register(nameof(RasterTileSize),
        typeof(int), typeof(UIComponent), new PropertyMetadata(512, OnRasterTileSizeChanged,
            static (_, value) => value is int size ? Math.Clamp(size, 64, 4096) : 512));

    private static void OnRasterTileSizeChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is UIComponent component)
        {
            component._rasterTileSize = component.GetValue<int>(RasterTileSizeProperty);
        }
    }

    public static readonly AdamantiumProperty RasterFrameBudgetProperty = AdamantiumProperty.Register(
        nameof(RasterFrameBudget), typeof(TimeSpan), typeof(UIComponent),
        new PropertyMetadata(TimeSpan.FromMilliseconds(4), OnRasterFrameBudgetChanged));

    private static void OnRasterFrameBudgetChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is UIComponent component)
        {
            component._rasterFrameBudget = component.GetValue<TimeSpan>(RasterFrameBudgetProperty);
        }
    }

    public static readonly AdamantiumProperty OpacityMaskProperty = AdamantiumProperty.Register(nameof(OpacityMask),
        typeof(Brush), typeof(UIComponent),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, OnOpacityMaskChanged));

    private static void OnOpacityMaskChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not UIComponent component)
        {
            return;
        }

        component._opacityMask = component.GetValue<Brush>(OpacityMaskProperty)?.ForRendering();
        RenderDirty.MarkStructural(component);
    }

    public static readonly AdamantiumProperty SoftEdgeProperty = AdamantiumProperty.Register(nameof(SoftEdge),
        typeof(double), typeof(UIComponent),
        new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsRender, OnSoftEdgeChanged));

    private static void OnSoftEdgeChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not UIComponent component)
        {
            return;
        }

        var edge = component.GetValue<double>(SoftEdgeProperty);
        var had = component._softEdge > 0;
        component._softEdge = double.IsFinite(edge) && edge > 0 ? edge : 0;
        component.ReconsiderLayer(had != component._softEdge > 0);
    }

    private void ReconsiderLayer(bool layerChanged)
    {
        if (layerChanged)
        {
            RenderDirty.MarkStructural(this);
        }
        else
        {
            InvalidateRender(false);
        }
    }

    public static readonly AdamantiumProperty ReflectionProperty = AdamantiumProperty.Register(nameof(Reflection),
        typeof(Reflection), typeof(UIComponent),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, OnReflectionChanged));

    private static void OnReflectionChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not UIComponent component)
        {
            return;
        }

        if (e.NewValue is Reflection reflection)
        {
            reflection.Changed += component.OnReflectionValuesChanged;
            component.Follow(ReflectionProperty, () => reflection.Changed -= component.OnReflectionValuesChanged);
        }
        else
        {
            component.Follow(ReflectionProperty, null);
        }

        component._reflection = component.GetValue<Reflection>(ReflectionProperty);
        component.OnReflectionValuesChanged(null, EventArgs.Empty);
    }

    private void OnReflectionValuesChanged(object sender, EventArgs e)
    {
        var shows = _reflection is { Shows: true };
        var had = _reflectionShows;
        _reflectionShows = shows;
        ReconsiderLayer(had != shows);
    }

    /// <summary>The clip's corner rounding when <see cref="ClipToBounds"/> is on. Unset takes the container's own corners, so
    /// a rounded Border clips the way it looks.</summary>
    public static readonly AdamantiumProperty ClipCornerRadiusProperty = AdamantiumProperty.Register(
        nameof(ClipCornerRadius), typeof(ProceduralGeometry.CornerRadius), typeof(UIComponent),
        new PropertyMetadata(default(ProceduralGeometry.CornerRadius), PropertyMetadataOptions.AffectsRender,
            OnClipCornerRadiusChanged));

    public ProceduralGeometry.CornerRadius ClipCornerRadius
    {
        get => GetValue<ProceduralGeometry.CornerRadius>(ClipCornerRadiusProperty);
        set => SetValue(ClipCornerRadiusProperty, value);
    }

    /// <inheritdoc />
    /// <remarks>The explicit clip radius when set, otherwise the container's OWN corners - so a rounded Border clips the
    /// way it is drawn without being told twice. Read through a virtual property because CornerRadius is declared
    /// separately by Control, Border, Image and Rectangle, and a panel declares none at all.</remarks>
    public virtual Vector4F ClipRadii
    {
        get
        {
            if (HasExplicitClipRadius)
            {
                var explicitRadius = ClipCornerRadius;
                return new Vector4F((float)explicitRadius.TopLeft, (float)explicitRadius.TopRight,
                    (float)explicitRadius.BottomRight, (float)explicitRadius.BottomLeft);
            }

            return OwnCornerRadii();
        }
    }

    /// <summary>The corners this container paints for itself, for <see cref="ClipRadii"/> to fall back on. Empty here -
    /// the types that actually have a CornerRadius override it.</summary>
    protected virtual Vector4F OwnCornerRadii() => Vector4F.Zero;

    /// <inheritdoc />
    /// <remarks>A clip rounded by its container's own corners cuts inside the stroke painted there; one given a radius
    /// of its own is taken as given.</remarks>
    public float ClipInset => HasExplicitClipRadius ? 0f : OwnStroke();

    /// <summary>The stroke this container paints along its edge, for <see cref="ClipInset"/>. None here.</summary>
    protected virtual float OwnStroke() => 0f;

    private bool HasExplicitClipRadius
    {
        get
        {
            var radius = ClipCornerRadius;
            return radius.TopLeft > 0 || radius.TopRight > 0 || radius.BottomRight > 0 || radius.BottomLeft > 0;
        }
    }

    /// <summary>Announces new corners or a new stroke on a container that clips by its own corners; every property feeding
    /// <see cref="OwnCornerRadii"/> or <see cref="OwnStroke"/> must call it, since the clip belongs to the whole subtree.
    /// </summary>
    protected static void NotifyOwnCornersChanged(AdamantiumComponent d)
    {
        if (d is not UIComponent { ClipToBounds: true, HasExplicitClipRadius: false } component) return;

        VisualTreeNotifications.RaiseClipChanged(component);
    }

    // Same reasoning as ClipToBounds: the clip belongs to the whole subtree, so a change is structural, not a repaint of
    // this element - which draws nothing of its own in the usual case.
    private static void OnClipCornerRadiusChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is UIComponent component) VisualTreeNotifications.RaiseClipChanged(component);
    }

    // As WPF's: what is set or bound states whether the element may be used; a disabled ancestor (FollowsAncestors) and
    // the element itself - a button whose command cannot run - can only take that away, never overwrite the binding.
    public static readonly AdamantiumProperty IsEnabledProperty = AdamantiumProperty.Register(nameof(IsEnabled),
        typeof(Boolean), typeof(UIComponent),
        new PropertyMetadata(true, PropertyMetadataOptions.FollowsAncestors, OnIsEnabledChanged,
            (a, value) => value is true && a is UIComponent { IsEnabledCore: false } ? false : value));

    /// <summary>Whether the element itself allows being used, beside what <see cref="IsEnabled"/> is set or bound to - a
    /// command source says whether its command can run. A subclass whose answer changes calls
    /// <c>CoerceValue(IsEnabledProperty)</c>.</summary>
    protected virtual bool IsEnabledCore => true;

    private static void OnIsEnabledChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        var component = (UIComponent)a;
        AutomationEvents.RaisePropertyChanged(component, AutomationProperty.IsEnabled, e.OldValue, e.NewValue);

        // No key reaches a disabled element: the top of the subtree just disabled - all of it by now - sends the focus up
        // to what can still take it, asked through the same tree, so a popup's content counts as its control's.
        if (!component.IsEnabled && component.AncestorsAllow(IsEnabledProperty) &&
            FocusManager.Focused is UIComponent focused && focused.InheritsThrough(component))
        {
            FocusManager.LeaveUnusable(focused);
        }
    }

    public static readonly AdamantiumProperty OpacityProperty = AdamantiumProperty.Register(nameof(Opacity),
        typeof(Double), typeof(UIComponent),
        new PropertyMetadata(1.0, PropertyMetadataOptions.AffectsPaint, OnOpacityChanged));

    // Only this element is marked: opacity rides a slot in the transform table that shaders compose at draw time. The render
    // cache re-bakes the few families that cannot read the slot.
    private static void OnOpacityChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not UIComponent component) return;
        // Field mirror, read in the hot bake/snapshot-capture path instead of GetValue (a lock + a box - see
        // hot-paths-must-not-use-property-system). Resolved value, NOT e.NewValue: a trigger-exit writes UnsetValue.
        component._opacity = component.GetValue<Double>(OpacityProperty);
        if (!Core.Media.Animation.Compositor.DrawsOpacity(component, OpacityProperty))
        {
            component.InvalidatePaint();
        }
    }

    public static readonly AdamantiumProperty RenderCloneStaggerProperty = AdamantiumProperty.Register(nameof(RenderCloneStagger),
        typeof(TimeSpan), typeof(UIComponent), new PropertyMetadata(TimeSpan.Zero, OnRenderCloneStaggerChanged));

    private static void OnRenderCloneStaggerChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not UIComponent component)
        {
            return;
        }

        component._renderCloneStagger = component.GetValue<TimeSpan>(RenderCloneStaggerProperty);
        component.InvalidateRender(false);
        RenderDirty.MarkGeometry(component);
    }

    public static readonly AdamantiumProperty SelfOpacityProperty = AdamantiumProperty.Register(nameof(SelfOpacity),
        typeof(Double), typeof(UIComponent),
        new PropertyMetadata(1.0, PropertyMetadataOptions.AffectsPaint, OnSelfOpacityChanged));

    // SelfOpacity fades ONLY this element's own draws, NOT its subtree (unlike Opacity). So a change re-bakes just this
    // element (AffectsPaint already marked it) - descendants' baked alpha never included it. Only the field mirror to keep.
    private static void OnSelfOpacityChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is UIComponent component)
            component._selfOpacity = component.GetValue<Double>(SelfOpacityProperty);
    }

    // A soft band around (or inside) this element's outline. Two properties rather than one with the offset zeroed:
    // a shadow has a DIRECTION and an aura does not, and a name that lies about that is a name you have to look up.
    // Neither grows the layout - see the remarks on the types themselves, and leave the room with Margin.
    public static readonly AdamantiumProperty AuraProperty = AdamantiumProperty.Register(nameof(Aura),
        typeof(Aura), typeof(UIComponent),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, OnAuraChanged));

    public static readonly AdamantiumProperty ShadowProperty = AdamantiumProperty.Register(nameof(Shadow),
        typeof(Shadow), typeof(UIComponent),
        new PropertyMetadata(null, PropertyMetadataOptions.AffectsRender, OnShadowChanged));

    private Aura _aura;
    private Shadow _shadow;

    /// <summary>Field mirrors (see <see cref="ZIndex"/>): both are read by EVERY draw command the record produces - the
    /// aura twice, for the still band and the living one - and both are null on almost every element. Kept current by
    /// the properties' own changed callbacks, so bindings, styles and triggers go through SetValue as before.</summary>
    public Aura Aura
    {
        get => _aura;
        set => SetValue(AuraProperty, value);
    }

    public Shadow Shadow
    {
        get => _shadow;
        set => SetValue(ShadowProperty, value);
    }

    // AffectsRender above covers a new INSTANCE; a value changed INSIDE the one already set raises Changed instead, and
    // that has to re-record too - otherwise animating a glow's radius does nothing until something else moves. Followed,
    // so a discard lets go: a glow shared from a view model held every element ever lit with it.
    private static void OnAuraChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not UIComponent component) return;
        if (e.NewValue is Aura aura)
        {
            aura.Changed += component.OnHaloChanged;
            component.Follow(AuraProperty, () => aura.Changed -= component.OnHaloChanged);
        }
        else
        {
            component.Follow(AuraProperty, null);
        }

        component._aura = component.GetValue<Aura>(AuraProperty);
    }

    private static void OnShadowChanged(AdamantiumComponent d, AdamantiumPropertyChangedEventArgs e)
    {
        if (d is not UIComponent component) return;
        if (e.NewValue is Shadow shadow)
        {
            shadow.Changed += component.OnHaloChanged;
            component.Follow(ShadowProperty, () => shadow.Changed -= component.OnHaloChanged);
        }
        else
        {
            component.Follow(ShadowProperty, null);
        }

        component._shadow = component.GetValue<Shadow>(ShadowProperty);
    }

    private void OnHaloChanged(object sender, EventArgs e) => InvalidateRender(false);

    private double _opacity = 1.0;       // hot-path mirror of Opacity (see OnOpacityChanged)
    private double _selfOpacity = 1.0;   // hot-path mirror of SelfOpacity
    private TimeSpan _renderCloneStagger;

    // Font family is INHERITED (like DataContext): set it on any element (a window, a panel) and every descendant's text
    // picks it up unless it sets its own. Default null = "inherit"; at the root a null resolves to DefaultFontFamily.
    // No layout flags here (they don't fire on inherited propagation anyway - see AdamantiumComponent.RaiseInheritedChange);
    // TextBlock OverrideMetadata's it with a callback that re-measures, which fires on both a direct set AND the cascade.
    public static readonly AdamantiumProperty FontFamilyProperty = AdamantiumProperty.Register(nameof(FontFamily),
        typeof(FontFamily), typeof(UIComponent),
        new PropertyMetadata(null, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    // Inherited, and declared once so the same property flows across Control, TextBlock and ContentPresenter; leaf types
    // override the metadata for their default.
    public static readonly AdamantiumProperty ForegroundProperty = AdamantiumProperty.Register(nameof(Foreground),
        typeof(Brush), typeof(UIComponent),
        new PropertyMetadata(null, PropertyMetadataOptions.Inherits));

    public Brush Foreground
    {
        get => GetValue<Brush>(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    // Inherited and declared once, like Foreground; AffectsMeasure also fires for an inherited change. Leaf types override
    // the metadata only for their default.
    public static readonly AdamantiumProperty FontSizeProperty = AdamantiumProperty.Register(nameof(FontSize),
        typeof(double), typeof(UIComponent),
        new PropertyMetadata(14.0, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>The inherited font size (DIPs) for text in this element and its descendants, unless one sets its own.</summary>
    public double FontSize
    {
        get => GetValue<double>(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public static readonly AdamantiumProperty FontWeightProperty = AdamantiumProperty.Register(nameof(FontWeight),
        typeof(FontWeight), typeof(UIComponent),
        new PropertyMetadata(FontWeight.Normal, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>How heavy the text is, 1 to 1000 (<c>FontWeight="SemiBold"</c>, <c>FontWeight="650"</c>): the family's
    /// face nearest to it draws the text in this element and its descendants.</summary>
    public FontWeight FontWeight
    {
        get => GetValue<FontWeight>(FontWeightProperty);
        set => SetValue(FontWeightProperty, value);
    }

    public static readonly AdamantiumProperty FontStyleProperty = AdamantiumProperty.Register(nameof(FontStyle),
        typeof(FontStyle), typeof(UIComponent),
        new PropertyMetadata(FontStyle.Normal, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Upright, italic or oblique text in this element and its descendants.</summary>
    public FontStyle FontStyle
    {
        get => GetValue<FontStyle>(FontStyleProperty);
        set => SetValue(FontStyleProperty, value);
    }

    public static readonly AdamantiumProperty FontSynthesisProperty = AdamantiumProperty.Register(nameof(FontSynthesis),
        typeof(FontSynthesis), typeof(UIComponent),
        new PropertyMetadata(FontSynthesis.None, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>What may be drawn for a bold or italic face the family lacks (<c>FontSynthesis="Weight, Style"</c>): a
    /// thickened or slanted face of the family's. None by default, so the nearest face is drawn as it is; a face the
    /// family has always wins.</summary>
    public FontSynthesis FontSynthesis
    {
        get => GetValue<FontSynthesis>(FontSynthesisProperty);
        set => SetValue(FontSynthesisProperty, value);
    }

    public static readonly AdamantiumProperty ColorPaletteProperty = AdamantiumProperty.Register(nameof(ColorPalette),
        typeof(int), typeof(UIComponent),
        new PropertyMetadata(0, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>The palette of a color font its color glyphs are drawn in (<c>ColorPalette="1"</c>), by its number in the
    /// font's 'CPAL' (<see cref="Adamantium.Fonts.IFont.ColorPalettes"/>); 0, the font's first, by default, and for a
    /// number the font lacks.</summary>
    public int ColorPalette
    {
        get => GetValue<int>(ColorPaletteProperty);
        set => SetValue(ColorPaletteProperty, value);
    }

    public static readonly AdamantiumProperty FontStretchProperty = AdamantiumProperty.Register(nameof(FontStretch),
        typeof(FontStretch), typeof(UIComponent),
        new PropertyMetadata(FontStretch.Normal, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>How wide the text is (<c>FontStretch="Condensed"</c>, <c>FontStretch="87.5%"</c>), when the family has
    /// faces of several widths.</summary>
    public FontStretch FontStretch
    {
        get => GetValue<FontStretch>(FontStretchProperty);
        set => SetValue(FontStretchProperty, value);
    }

    public static readonly AdamantiumProperty TextDirectionProperty = AdamantiumProperty.Register(nameof(TextDirection),
        typeof(TextDirection), typeof(UIComponent),
        new PropertyMetadata(TextDirection.Auto, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Which way the paragraphs of the text in this element and its descendants run: <c>LeftToRight</c>,
    /// <c>RightToLeft</c>, or <c>Auto</c> (the default), each paragraph by its first strong character. Hebrew and
    /// Arabic run right to left inside a paragraph either way.</summary>
    public TextDirection TextDirection
    {
        get => GetValue<TextDirection>(TextDirectionProperty);
        set => SetValue(TextDirectionProperty, value);
    }

    public static readonly AdamantiumProperty HyphensProperty = AdamantiumProperty.Register(nameof(Hyphens),
        typeof(Hyphens), typeof(UIComponent),
        new PropertyMetadata(Hyphens.Manual, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Where words of the text in this element and its descendants, wrapped by words, may break across lines,
    /// a hyphen ending the line: <c>Manual</c> (the default) only at soft hyphens (U+00AD), <c>Auto</c> also where the
    /// hyphenation patterns of the text's <see cref="Language"/> allow, <c>None</c> nowhere.</summary>
    public Hyphens Hyphens
    {
        get => GetValue<Hyphens>(HyphensProperty);
        set => SetValue(HyphensProperty, value);
    }

    public static readonly AdamantiumProperty HyphenLimitProperty = AdamantiumProperty.Register(nameof(HyphenLimit),
        typeof(int), typeof(UIComponent),
        new PropertyMetadata(0, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure),
        value => value is >= 0);

    /// <summary>The most lines in a row of the text in this element and its descendants that may end in a hyphen
    /// breaking a word, as InDesign's hyphen limit: past it a word goes down whole, unless it is alone on its line;
    /// hyphens of the text itself are not counted. 0, the default, sets no limit.</summary>
    public int HyphenLimit
    {
        get => GetValue<int>(HyphenLimitProperty);
        set => SetValue(HyphenLimitProperty, value);
    }

    public static readonly AdamantiumProperty LineBreakingProperty = AdamantiumProperty.Register(nameof(LineBreaking),
        typeof(LineBreaking), typeof(UIComponent),
        new PropertyMetadata(LineBreaking.Greedy, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>How the text in this element and its descendants, wrapped by words, is broken into lines: <c>Greedy</c>
    /// (the default) a line at a time, <c>Paragraph</c> a paragraph at a time, as TeX and InDesign set text - evenly
    /// spaced lines, an even ragged edge, fewer hyphens.</summary>
    public LineBreaking LineBreaking
    {
        get => GetValue<LineBreaking>(LineBreakingProperty);
        set => SetValue(LineBreakingProperty, value);
    }

    public static readonly AdamantiumProperty TabStopsProperty = AdamantiumProperty.Register(nameof(TabStops),
        typeof(TabStopList), typeof(UIComponent),
        new PropertyMetadata(null, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Where tabs in the text of this element and its descendants stop, how the text after each lines up and
    /// what fills the gap: <c>TabStops="120, 300 Right Leader=., 400 Decimal"</c>. Past the last stop, and unset, a tab
    /// stops every four spaces.</summary>
    public TabStopList TabStops
    {
        get => GetValue<TabStopList>(TabStopsProperty);
        set => SetValue(TabStopsProperty, value);
    }

    public static readonly AdamantiumProperty OpticalMarginAlignmentProperty = AdamantiumProperty.Register(
        nameof(OpticalMarginAlignment), typeof(bool), typeof(UIComponent),
        new PropertyMetadata(false, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Whether punctuation and hyphens at the edges of lines of the text in this element and its descendants
    /// hang partly past the margin, as InDesign's Optical Margin Alignment does, so the edge looks straight.</summary>
    public bool OpticalMarginAlignment
    {
        get => GetValue<bool>(OpticalMarginAlignmentProperty);
        set => SetValue(OpticalMarginAlignmentProperty, value);
    }

    public static readonly AdamantiumProperty WordSpacingProperty = AdamantiumProperty.Register(nameof(WordSpacing),
        typeof(SpacingRange), typeof(UIComponent),
        new PropertyMetadata(SpacingRange.Words, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>How wide the spaces between words of the text in this element and its descendants are, as shares of
    /// the font's space, and how far justified lines may squeeze and stretch them: <c>WordSpacing="80% 100% 133%"</c>
    /// (InDesign's, the default).</summary>
    public SpacingRange WordSpacing
    {
        get => GetValue<SpacingRange>(WordSpacingProperty);
        set => SetValue(WordSpacingProperty, value);
    }

    public static readonly AdamantiumProperty LetterSpacingProperty = AdamantiumProperty.Register(nameof(LetterSpacing),
        typeof(SpacingRange), typeof(UIComponent),
        new PropertyMetadata(SpacingRange.Letters, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>What is added between letters of the text in this element and its descendants, as shares of the
    /// font's space, and how far justified lines may change it once their spaces are at their limits:
    /// <c>LetterSpacing="-5% 0% 10%"</c>; none by default. Arabic and other joined scripts are never spaced.</summary>
    public SpacingRange LetterSpacing
    {
        get => GetValue<SpacingRange>(LetterSpacingProperty);
        set => SetValue(LetterSpacingProperty, value);
    }

    public static readonly AdamantiumProperty GlyphScalingProperty = AdamantiumProperty.Register(nameof(GlyphScaling),
        typeof(SpacingRange), typeof(UIComponent),
        new PropertyMetadata(new SpacingRange(1, 1, 1), PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure),
        value => value is SpacingRange range && TextComposition.ScalesGlyphs(range));

    /// <summary>How wide glyphs of the text in this element and its descendants are drawn, as shares of their own
    /// width, and how far justified lines may narrow and widen them once their spacing is at its limits:
    /// <c>GlyphScaling="97% 100% 103%"</c>; 100% throughout by default, the minimum above 0.</summary>
    public SpacingRange GlyphScaling
    {
        get => GetValue<SpacingRange>(GlyphScalingProperty);
        set => SetValue(GlyphScalingProperty, value);
    }

    public static readonly AdamantiumProperty JustificationAlternatesProperty = AdamantiumProperty.Register(
        nameof(JustificationAlternates), typeof(bool), typeof(UIComponent),
        new PropertyMetadata(true, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Whether justified lines of the text in this element and its descendants may take the wider glyphs
    /// their font offers for justification ('jalt', as Hebrew's wide letters) before scaling glyphs. True by
    /// default.</summary>
    public bool JustificationAlternates
    {
        get => GetValue<bool>(JustificationAlternatesProperty);
        set => SetValue(JustificationAlternatesProperty, value);
    }

    public static readonly AdamantiumProperty KashidasProperty = AdamantiumProperty.Register(nameof(Kashidas),
        typeof(bool), typeof(UIComponent),
        new PropertyMetadata(true, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Whether justified lines of Arabic and other joined scripts in this element and its descendants stretch
    /// their words with kashidas once their spaces are at their maximum. True by default.</summary>
    public bool Kashidas
    {
        get => GetValue<bool>(KashidasProperty);
        set => SetValue(KashidasProperty, value);
    }

    public static readonly AdamantiumProperty TextSpacingTrimProperty = AdamantiumProperty.Register(
        nameof(TextSpacingTrim), typeof(TextSpacingTrim), typeof(UIComponent),
        new PropertyMetadata(TextSpacingTrim.Normal, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>How fullwidth CJK punctuation of the text in this element and its descendants gives up its blank half,
    /// as CSS's text-spacing-trim: side by side and where a line would not fit otherwise by default.</summary>
    public TextSpacingTrim TextSpacingTrim
    {
        get => GetValue<TextSpacingTrim>(TextSpacingTrimProperty);
        set => SetValue(TextSpacingTrimProperty, value);
    }

    public static readonly AdamantiumProperty HangingPunctuationProperty = AdamantiumProperty.Register(
        nameof(HangingPunctuation), typeof(HangingPunctuation), typeof(UIComponent),
        new PropertyMetadata(HangingPunctuation.AllowEnd, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Whether a CJK comma or full stop of the text in this element and its descendants hangs past the end of
    /// a line, as CSS's hanging-punctuation: where it would not fit otherwise by default.</summary>
    public HangingPunctuation HangingPunctuation
    {
        get => GetValue<HangingPunctuation>(HangingPunctuationProperty);
        set => SetValue(HangingPunctuationProperty, value);
    }

    public static readonly AdamantiumProperty LastLineAlignmentProperty = AdamantiumProperty.Register(
        nameof(LastLineAlignment), typeof(HorizontalTextAlignment), typeof(UIComponent),
        new PropertyMetadata(HorizontalTextAlignment.Left, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Where the last line of a justified paragraph in this element and its descendants stands: at its start
    /// (the default), centered, at its end, or justified too.</summary>
    public HorizontalTextAlignment LastLineAlignment
    {
        get => GetValue<HorizontalTextAlignment>(LastLineAlignmentProperty);
        set => SetValue(LastLineAlignmentProperty, value);
    }

    public static readonly AdamantiumProperty SingleWordJustificationProperty = AdamantiumProperty.Register(
        nameof(SingleWordJustification), typeof(HorizontalTextAlignment), typeof(UIComponent),
        new PropertyMetadata(HorizontalTextAlignment.Left, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Where a justified line holding a single word stands: at its start (the default), centered, at its end,
    /// or justified, its letters spread across the line.</summary>
    public HorizontalTextAlignment SingleWordJustification
    {
        get => GetValue<HorizontalTextAlignment>(SingleWordJustificationProperty);
        set => SetValue(SingleWordJustificationProperty, value);
    }

    public static readonly AdamantiumProperty TrackingProperty = AdamantiumProperty.Register(nameof(Tracking),
        typeof(double), typeof(UIComponent),
        new PropertyMetadata(0.0, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Space added after each character of the text in this element and its descendants, in thousandths of
    /// an em, as InDesign's tracking; negative draws the letters closer. 0 by default.</summary>
    public double Tracking
    {
        get => GetValue<double>(TrackingProperty);
        set => SetValue(TrackingProperty, value);
    }

    public static readonly AdamantiumProperty TextTrimmingProperty = AdamantiumProperty.Register(nameof(TextTrimming),
        typeof(TextTrimming), typeof(UIComponent),
        new PropertyMetadata(TextTrimming.None, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>How a line of the text in this element and its descendants is cut when it does not fit: not at all by
    /// default. Set on a presenter, it cuts what its template shows as well as the label it makes for a string.</summary>
    public TextTrimming TextTrimming
    {
        get => GetValue<TextTrimming>(TextTrimmingProperty);
        set => SetValue(TextTrimmingProperty, value);
    }

    public static readonly AdamantiumProperty KerningProperty = AdamantiumProperty.Register(nameof(Kerning),
        typeof(TextKerning), typeof(UIComponent),
        new PropertyMetadata(TextKerning.Metrics, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Where the space between two letters of the text in this element and its descendants comes from, as
    /// InDesign's kerning: the font's pairs (the default), the letters' outlines (<see cref="TextKerning.Optical"/>) or
    /// neither.</summary>
    public TextKerning Kerning
    {
        get => GetValue<TextKerning>(KerningProperty);
        set => SetValue(KerningProperty, value);
    }

    public static readonly AdamantiumProperty BaselineGridStepProperty = AdamantiumProperty.Register(
        nameof(BaselineGridStep), typeof(double), typeof(UIComponent),
        new PropertyMetadata(double.NaN, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>How far apart the lines of a baseline grid are, as InDesign's: the baselines of the text blocks in this
    /// element and its descendants move down onto it, so text of every size and in every column keeps one rhythm. The
    /// grid starts at the top of the element it is set on. NaN (the default) is no grid.</summary>
    public double BaselineGridStep
    {
        get => GetValue<double>(BaselineGridStepProperty);
        set => SetValue(BaselineGridStepProperty, value);
    }

    public static readonly AdamantiumProperty BaselineGridOffsetProperty = AdamantiumProperty.Register(
        nameof(BaselineGridOffset), typeof(double), typeof(UIComponent),
        new PropertyMetadata(0.0, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Where the first line of the baseline grid lies below the top of the element
    /// <see cref="BaselineGridStep"/> is set on. 0 by default.</summary>
    public double BaselineGridOffset
    {
        get => GetValue<double>(BaselineGridOffsetProperty);
        set => SetValue(BaselineGridOffsetProperty, value);
    }

    public static readonly AdamantiumProperty BaselineGridFirstLineOnlyProperty = AdamantiumProperty.Register(
        nameof(BaselineGridFirstLineOnly), typeof(bool), typeof(UIComponent),
        new PropertyMetadata(false, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Whether only the first line of each paragraph goes onto the baseline grid, the lines after it keeping
    /// their own spacing. False by default.</summary>
    public bool BaselineGridFirstLineOnly
    {
        get => GetValue<bool>(BaselineGridFirstLineOnlyProperty);
        set => SetValue(BaselineGridFirstLineOnlyProperty, value);
    }

    public static readonly AdamantiumProperty LineHeightProperty = AdamantiumProperty.Register(nameof(LineHeight),
        typeof(double), typeof(UIComponent),
        new PropertyMetadata(double.NaN, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>How far apart the baselines of lines of the text in this element and its descendants are, as WPF's
    /// line height: the extra room over the font's own (or what it lacks) is split above and below the text. NaN (the
    /// default) takes the font's.</summary>
    public double LineHeight
    {
        get => GetValue<double>(LineHeightProperty);
        set => SetValue(LineHeightProperty, value);
    }

    public static readonly AdamantiumProperty LineStackingStrategyProperty = AdamantiumProperty.Register(
        nameof(LineStackingStrategy), typeof(LineStackingStrategy), typeof(UIComponent),
        new PropertyMetadata(LineStackingStrategy.MaxHeight,
            PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Whether a line of the text in this element and its descendants grows to hold larger text or a taller
    /// control (the default), or every line is exactly <see cref="LineHeight"/> high.</summary>
    public LineStackingStrategy LineStackingStrategy
    {
        get => GetValue<LineStackingStrategy>(LineStackingStrategyProperty);
        set => SetValue(LineStackingStrategyProperty, value);
    }

    public static readonly AdamantiumProperty LineSpacingProperty = AdamantiumProperty.Register(nameof(LineSpacing),
        typeof(double), typeof(UIComponent),
        new PropertyMetadata(0.0, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Space added between lines of the text in this element and its descendants, below every line but the
    /// last; 0 by default.</summary>
    public double LineSpacing
    {
        get => GetValue<double>(LineSpacingProperty);
        set => SetValue(LineSpacingProperty, value);
    }

    public static readonly AdamantiumProperty FontFeaturesProperty = AdamantiumProperty.Register(nameof(FontFeatures),
        typeof(FontFeatureList), typeof(UIComponent),
        new PropertyMetadata(null, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>OpenType features for the text in this element and its descendants, after the ones
    /// <see cref="Typography"/> asks for: <c>FontFeatures="liga=0, ss01"</c>.</summary>
    public FontFeatureList FontFeatures
    {
        get => GetValue<FontFeatureList>(FontFeaturesProperty);
        set => SetValue(FontFeaturesProperty, value);
    }

    public static readonly AdamantiumProperty FontVariationsProperty = AdamantiumProperty.Register(nameof(FontVariations),
        typeof(FontVariationList), typeof(UIComponent),
        new PropertyMetadata(null, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>Axis values of a variable font for the text in this element and its descendants, over the ones
    /// <see cref="FontWeight"/>, <see cref="FontStretch"/> and <see cref="FontStyle"/> set:
    /// <c>FontVariations="GRAD=150, opsz=36"</c>.</summary>
    public FontVariationList FontVariations
    {
        get => GetValue<FontVariationList>(FontVariationsProperty);
        set => SetValue(FontVariationsProperty, value);
    }

    public static readonly AdamantiumProperty LanguageProperty = AdamantiumProperty.Register(nameof(Language),
        typeof(string), typeof(UIComponent),
        new PropertyMetadata(null, PropertyMetadataOptions.Inherits | PropertyMetadataOptions.AffectsMeasure));

    /// <summary>The language of the text in this element and its descendants, as a BCP 47 tag ("sr", "zh-Hant"): it picks
    /// the font's local letter forms. Unset, text is in the application's language
    /// (<see cref="Adamantium.Localization.Languages.Current"/>).</summary>
    public string Language
    {
        get => GetValue<string>(LanguageProperty);
        set => SetValue(LanguageProperty, value);
    }

    protected override string TextLanguage => Language ?? Adamantium.Localization.Languages.Current;

    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        // Its own language, or an owner's, is read on the next pass, as the application's is; out of the tree, on attach.
        if (e.Property == LanguageProperty && IsAttachedToVisualTree && MissedALanguage)
        {
            LayoutManager.For(this).InvalidateLanguage(this);
        }
    }

    /// <summary>The face of <paramref name="family"/> this element's text is set in: the one nearest to its
    /// <see cref="FontWeight"/>, <see cref="FontStyle"/> and <see cref="FontStretch"/>. A control that lays out text of
    /// its own lays it out in this face, as a text block does. A family the system
    /// does not have is set in <see cref="DefaultFontFamily"/>, as a browser sets it.</summary>
    public IFont ResolveFont(FontFamily family)
    {
        var font = Installed(family).GetFont(FontWeight, FontStyle, FontStretch);
        return FontVariations?.Apply(font) ?? font;
    }

    /// <summary>The face <see cref="ResolveFont"/> gives, without waiting for its file to be parsed: false while it
    /// loads, with the family's own face standing in (<see cref="FontFamily.TryGetFont"/>). A render with no next frame
    /// (<see cref="FontAtlasStore.SynchronousFill"/>) waits instead. A control that got false asks to be told when fonts
    /// arrive (<see cref="WaitForFonts"/>).</summary>
    public bool TryResolveFont(FontFamily family, out IFont font) =>
        TryResolveFont(family, FontWeight, FontStyle, FontStretch, FontVariations, out font);

    /// <summary>The face of <paramref name="family"/> nearest to the weight, slant and width given (a run's own), as
    /// <see cref="TryResolveFont(FontFamily, out IFont)"/> finds it.</summary>
    public bool TryResolveFont(FontFamily family, FontWeight weight, FontStyle style, FontStretch stretch, out IFont font) =>
        TryResolveFont(family, weight, style, stretch, null, out font);

    /// <summary>The face <see cref="TryResolveFont(FontFamily, FontWeight, FontStyle, FontStretch, out IFont)"/> finds,
    /// with <paramref name="variations"/> over its axis values.</summary>
    public bool TryResolveFont(FontFamily family, FontWeight weight, FontStyle style, FontStretch stretch,
        FontVariationList variations, out IFont font)
    {
        bool ready;
        family = Installed(family);
        if (FontAtlasStore.SynchronousFill)
        {
            font = family.GetFont(weight, style, stretch);
            ready = true;
        }
        else
        {
            ready = family.TryGetFont(weight, style, stretch, out font);
        }

        font = variations?.Apply(font) ?? font;
        return ready;
    }

    private static FontFamily Installed(FontFamily family) => family.IsInstalled ? family : DefaultFontFamily;

    /// <summary>Asks to be told, on the loop, when a font file finishes loading: <see cref="OnFontsArrived"/>.
    /// <paramref name="loadsSeen"/> is <see cref="TypefaceStore.LoadedCount"/> read before the fonts were asked for, so
    /// one that arrived meanwhile is not missed.</summary>
    protected void WaitForFonts(int loadsSeen) => FontArrivals.Wait(this, loadsSeen);

    /// <summary>A font file this element waited for (<see cref="WaitForFonts"/>) has loaded: lay the text out again.
    /// Measures again by default.</summary>
    protected internal virtual void OnFontsArrived()
    {
        (this as IMeasurableComponent)?.InvalidateMeasure();
    }

    /// <summary>What the text of this element is shaped with: the features <see cref="Typography"/> and
    /// <see cref="FontFeatures"/> ask for, the <see cref="Language"/> - the application's when unset - and the
    /// <see cref="ColorPalette"/>, as attributes for a whole text; null when there are none. A control that lays out text of its own lays it out with these, as
    /// a text block does.</summary>
    public TextAttributes TextShaping()
    {
        var features = Typography.FeaturesOf(this, FontFeatures);
        var language = Language ?? Languages.Current;
        int? palette = ColorPalette != 0 ? ColorPalette : null;
        if (features == null && language == null && palette == null)
        {
            return null;
        }

        return new TextAttributes { Features = features, Language = language, ColorPalette = palette };
    }

    /// <summary>What text set in <paramref name="font"/>, the face <see cref="ResolveFont"/> found, is shaped with: the
    /// <see cref="TextShaping()"/> of this element, and a bold or italic drawn for what the face lacks when
    /// <see cref="FontSynthesis"/> allows it (<see cref="FontSynthesisRules"/>).</summary>
    public TextAttributes TextShaping(IFont font)
    {
        var shaping = TextShaping();
        var synthesis = FontSynthesisRules.Needed(font, FontWeight, FontStyle, FontSynthesis);
        return synthesis == FontSynthesis.None
            ? shaping
            : (shaping ?? TextAttributes.Empty).With(new TextAttributes { Synthesis = synthesis });
    }

    /// <summary>How lines of the text of this element are composed: its <see cref="Hyphens"/>,
    /// <see cref="WordSpacing"/>, <see cref="LastLineAlignment"/> and the rest, as one value. <paramref name="last"/>
    /// itself when it holds them all still, so a control that keeps its last answer tells a change by reference and
    /// allocates nothing while none comes.</summary>
    public TextComposition ResolveTextComposition(TextComposition last = null)
    {
        var hyphens = Hyphens;
        var hyphenLimit = HyphenLimit;
        var lineBreaking = LineBreaking;
        var opticalMargins = OpticalMarginAlignment;
        var wordSpacing = WordSpacing;
        var letterSpacing = LetterSpacing;
        var glyphScaling = GlyphScaling;
        var alternates = JustificationAlternates;
        var kashidas = Kashidas;
        var spacingTrim = TextSpacingTrim;
        var hanging = HangingPunctuation;
        var lastLine = LastLineAlignment;
        var singleWord = SingleWordJustification;
        if (last != null && last.Hyphens == hyphens && last.HyphenLimit == hyphenLimit
            && last.LineBreaking == lineBreaking && last.OpticalMarginAlignment == opticalMargins
            && last.WordSpacing.Equals(wordSpacing) && last.LetterSpacing.Equals(letterSpacing)
            && last.GlyphScaling.Equals(glyphScaling) && last.JustificationAlternates == alternates
            && last.Kashidas == kashidas && last.SpacingTrim == spacingTrim && last.HangingPunctuation == hanging
            && last.LastLineAlignment == lastLine && last.SingleWordJustification == singleWord)
        {
            return last;
        }

        return new TextComposition
        {
            Hyphens = hyphens,
            HyphenLimit = hyphenLimit,
            LineBreaking = lineBreaking,
            OpticalMarginAlignment = opticalMargins,
            WordSpacing = wordSpacing,
            LetterSpacing = letterSpacing,
            GlyphScaling = glyphScaling,
            JustificationAlternates = alternates,
            Kashidas = kashidas,
            SpacingTrim = spacingTrim,
            HangingPunctuation = hanging,
            LastLineAlignment = lastLine,
            SingleWordJustification = singleWord,
        };
    }

    /// <summary>Whether text laid out with <paramref name="left"/> and with <paramref name="right"/> - two answers of
    /// <see cref="TextShaping()"/> - shapes alike, so a layout made with one still stands for the other.</summary>
    public static bool ShapesLike(TextAttributes left, TextAttributes right)
    {
        if (left == null || right == null)
        {
            return left == right;
        }

        return left.ShapesLike(right);
    }

    // Inherited, so a container's cursor reaches the template part the pointer enters; declared here so every node the
    // inheritance walks has it.
    public static readonly AdamantiumProperty CursorProperty = AdamantiumProperty.Register(nameof(Cursor),
        typeof(Cursor), typeof(UIComponent),
        new PropertyMetadata(Cursor.Default, PropertyMetadataOptions.Inherits, OnCursorChanged));

    public Cursor Cursor
    {
        get => GetValue<Cursor>(CursorProperty);
        set => SetValue(CursorProperty, value);
    }

    // Applies a cursor changed without a mouse enter (a separator, a grip); only the element under the pointer may, and the
    // deepest one speaks last.
    private static void OnCursorChanged(AdamantiumComponent component, AdamantiumPropertyChangedEventArgs e)
    {
        if (component is UIComponent { } element and IInputComponent { IsPointerOver: true })
        {
            Mouse.Cursor = element.Cursor;
        }
    }

    #endregion

    #region Events
    
    public event EventHandler<VisualParentChangedEventArgs> VisualParentChanged;
    
    #endregion

    #region Properties

    //public Vector2 Location { get; internal set; }

    private Visibility _visibility = Visibility.Visible;

    /// <summary>Whether this component is drawn and takes part in layout. The getter reads a field mirror, since this is the
    /// hottest property in the engine.</summary>
    public Visibility Visibility
    {
        get => _visibility;
        set => SetValue(VisibilityProperty, value);
    }

    public Guid RenderId { get; }

    private bool _clipToBounds;
    private bool _isLayer;
    private DrawingMode _drawingMode;
    private int _rasterTileSize = 512;
    private TimeSpan _rasterFrameBudget = TimeSpan.FromMilliseconds(4);
    private Brush _opacityMask;
    private double _softEdge;
    private Reflection _reflection;
    private bool _reflectionShows;

    /// <summary>Field mirror (see <see cref="ZIndex"/>): read by every layout SNAPSHOT and every draw command - ~10000 of
    /// each per frame on a tile grid.</summary>
    public Boolean ClipToBounds
    {
        get => _clipToBounds;
        set => SetValue(ClipToBoundsProperty, value);
    }

    /// <summary>See <see cref="IUIComponent.IsLayer"/>. The getter reads a mirror, so the draw walk pays no lookup.</summary>
    public bool IsLayer
    {
        get => _isLayer;
        set => SetValue(IsLayerProperty, value);
    }

    /// <summary>See <see cref="IUIComponent.DrawingMode"/>. The getter reads a mirror, so the draw walk pays no lookup.
    /// </summary>
    public DrawingMode DrawingMode
    {
        get => _drawingMode;
        set => SetValue(DrawingModeProperty, value);
    }

    /// <summary>See <see cref="IUIComponent.RasterTileSize"/>; 512 by default, from 64 to 4096.</summary>
    public int RasterTileSize
    {
        get => _rasterTileSize;
        set => SetValue(RasterTileSizeProperty, value);
    }

    /// <summary>See <see cref="IUIComponent.RasterFrameBudget"/>; 4 ms by default.</summary>
    public TimeSpan RasterFrameBudget
    {
        get => _rasterFrameBudget;
        set => SetValue(RasterFrameBudgetProperty, value);
    }

    /// <summary>See <see cref="IUIComponent.OpacityMask"/>.</summary>
    public Brush OpacityMask
    {
        get => _opacityMask;
        set => SetValue(OpacityMaskProperty, value);
    }

    /// <summary>See <see cref="IUIComponent.SoftEdge"/>.</summary>
    public double SoftEdge
    {
        get => _softEdge;
        set => SetValue(SoftEdgeProperty, value);
    }

    /// <summary>See <see cref="IUIComponent.Reflection"/>.</summary>
    public Reflection Reflection
    {
        get => _reflection;
        set => SetValue(ReflectionProperty, value);
    }
    public Double Opacity
    {
        get => _opacity;   // field mirror (hot path: composed per drawn component); the setter still goes through the store
        set => SetValue(OpacityProperty, value);
    }

    /// <summary>Opacity applied to THIS element's own rendering only - it is NOT composited onto descendants the way
    /// <see cref="Opacity"/> is. Fades a control's own chrome (its background/border/fill) while its content stays put.
    /// Multiplies with <see cref="Opacity"/> for this element's draws. 1.0 = opaque.</summary>
    public Double SelfOpacity
    {
        get => _selfOpacity;
        set => SetValue(SelfOpacityProperty, value);
    }

    public bool IsEnabled
    {
        get => GetValue<Boolean>(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    public Boolean IsHitTestVisible
    {
        get => GetValue<Boolean>(IsHitTestVisibleProperty);
        set => SetValue(IsHitTestVisibleProperty, value);
    }

    /// <summary>The inherited font family for text in this element and its descendants. Unset (null) means "inherit from
    /// the parent"; at the root a null resolves to <see cref="DefaultFontFamily"/>.</summary>
    public FontFamily FontFamily
    {
        get => GetValue<FontFamily>(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    #endregion

    private static FontFamily _defaultFontFamilyOverride;

    /// <summary>The fallback font used when no <see cref="FontFamily"/> is set anywhere up the tree. By default it is the
    /// CURRENT THEME's <see cref="Theme.FontFamily"/> - the theme owns the look; assign this to override globally
    /// regardless of theme. The per-platform default itself lives in the theme (<see cref="Theme.SystemDefaultFontFamily"/>).</summary>
    public static FontFamily DefaultFontFamily
    {
        get => _defaultFontFamilyOverride
            ?? UIAppContext.Current?.ThemeManager?.CurrentTheme?.FontFamily
            ?? Theme.SystemDefaultFontFamily;   // no theme yet (e.g. headless tests)
        set => _defaultFontFamilyOverride = value;
    }

    public UIComponent()
    {
        RenderId = Guid.NewGuid();

        // The mirror starts at the type's own default: a type that turns clipping on by default (RevealDecorator) has no
        // change to announce it.
        _clipToBounds = (bool)ClipToBoundsProperty.GetDefaultMetadata(GetType()).DefaultValue;

        // A visual root (e.g. a window) has no parent, so SetVisualParent never attaches it. Seed RootVisual to
        // itself here so the root reports IsAttachedToVisualTree = true.
        if (this is IRootVisualComponent root) RootVisual = root;
    }

    private bool _isGeometryValid;

    public bool IsGeometryValid
    {
        get => _isGeometryValid;
        // Going INVALID = this element's rendered geometry is now stale (InvalidateRender / measure / arrange-resize /
        // opacity / visibility all route here). That is the single choke point the clean-frame fast path keys off, so
        // bump the global render revision. Going valid again (after Render re-records) is not a scene change - no bump.
        protected set
        {
            _isGeometryValid = value;
            if (!value) VisualTreeNotifications.RaiseContentInvalidated(this);   // what it draws is stale -> it re-renders
        }
    }

    public Size<double> RenderSize
    {
        get => Visibility == Visibility.Collapsed ? Size<double>.Zero : renderSize;
        set
        {
            if (renderSize != value)
            {
                previousRenderSize = renderSize;
                sizeChanged = true;
                VisualTreeNotifications.RaiseContentInvalidated(this);   // a resize changes what it draws
            }
            renderSize = value;
        }
    }

    /// <summary>Only the paint changed - do NOT touch IsGeometryValid. That flag is what makes the recorder re-run OnRender
    /// and rebuild this element's draw commands, and none of that is needed for a new color: the commands are the same, the
    /// units are the same, and the GPU data they bake from the brush is all that is stale.</summary>
    public void InvalidatePaint()
    {
        VisualTreeNotifications.RaisePaintInvalidated(this);
        OnPaintInvalidated();
    }

    /// <summary>The element's draw commands are stale (<see cref="InvalidateRender"/>): for an element whose content
    /// other elements show part of.</summary>
    protected virtual void OnRenderInvalidated()
    {
    }

    /// <summary>Only the element's paint changed (<see cref="InvalidatePaint"/>).</summary>
    protected virtual void OnPaintInvalidated()
    {
    }

    /// <summary>The last record produced no draw commands, so a re-layout need not re-record it. Never latched from a record
    /// taken at zero size, which says nothing about later sizes.</summary>
    public bool DrawsNothing
    {
        get => _drawsNothing;
        set => _drawsNothing = value && RenderSize.Width > 0 && RenderSize.Height > 0;
    }

    private bool _drawsNothing;

    public bool GeometryStaleByContent { get; private set; }

    // A re-layout invalidates a component's recorded geometry ONLY through what it draws: same commands, new size. So a
    // component that draws NOTHING has nothing for a resize to invalidate - and it still gets marked, because the mark is
    // also what re-freezes its layout snapshot (a container that clips must clip at its new size). What it does not get
    // is a re-record. Its children are untouched: they carry their own flags and are marked in their own right.
    protected void InvalidateGeometryFromLayout() => IsGeometryValid = false;

    public void InvalidateRender(bool invalidateChildren)
    {
        GeometryStaleByContent = true;
        IsGeometryValid = false;
        OnRenderInvalidated();
        // The child collection is null until the UIComponent ctor runs; a property-changed callback (e.g. Opacity's)
        // can fire earlier, while the base ctor applies defaults - guard so an early invalidate is a harmless no-op.
        // Reading VisualChildrenCollection here would BUILD one; a component with no children has nothing to cascade into.
        if (!invalidateChildren || _visualChildren == null)
        {
            return;
        }

        foreach (var uiComponent in _visualChildren)
        {
            uiComponent.InvalidateRender(true);
        }
    }

    /// <summary>
    /// Tests whether a control's size can be changed by a layout pass.
    /// </summary>
    /// <param name="control">The control.</param>
    /// <returns>True if the control's size can change; otherwise false.</returns>
    private static bool IsResizable(MeasurableUIComponent control)
    {
        return Double.IsNaN(control.Width) || Double.IsNaN(control.Height);
    }

    public void Render(IDrawingContext context)
    {
        if (IsGeometryValid) return;

        try
        {
            OnRender(context);
        }
        catch (Exception e)
        {
            ReportRenderFailure(e);
        }

        IsGeometryValid = true;
        GeometryStaleByContent = false;
        OnRenderCompleted();
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> ReportedRenderFailures = new();

    // One component throwing from OnRender must not abandon the whole record pass; it is marked recorded rather than retried
    // every frame, and the next invalidation tries again.
    private void ReportRenderFailure(Exception e)
    {
        var key = $"{GetType().FullName}:{e.GetType().FullName}:{e.Message}";
        if (!ReportedRenderFailures.TryAdd(key, 0)) return;

        Serilog.Log.Logger.Error(e,
            "Rendering {ControlType} failed; it draws nothing this frame. The rest of the scene is unaffected.",
            GetType().FullName);
    }

    // Replays OnRender for an off-screen snapshot of a live element without touching its render state, so the window loop is
    // not woken into a concurrent render.
    public void RenderReadOnly(IDrawingContext context) => OnRender(context);

    public event EventHandler<VisualTreeAttachmentEventArgs> AttachedToVisualTreeEvent;
    public event EventHandler<VisualTreeAttachmentEventArgs> DetachedFromVisualTreeEvent;

    /// <summary>
    /// Tests whether any of a <see cref="Rect"/>'s properties include negative values, a NaN or Infinity.
    /// </summary>
    /// <param name="rect">The rect.</param>
    /// <returns>True if the rect is invalid; otherwise false.</returns>
    protected static bool IsInvalidRect(Rect rect)
    {
        return rect.Width < 0 || rect.Height < 0 ||
               Double.IsInfinity(rect.X) || Double.IsInfinity(rect.Y) ||
               Double.IsInfinity(rect.Width) || Double.IsInfinity(rect.Height) ||
               Double.IsNaN(rect.X) || Double.IsNaN(rect.Y) ||
               Double.IsNaN(rect.Width) || Double.IsNaN(rect.Height);
    }

    /// <summary>
    /// Tests whether any of a <see cref="Size"/>'s properties include negative values, a NaN or Infinity.
    /// </summary>
    /// <param name="size">The size.</param>
    /// <returns>True if the size is invalid; otherwise false.</returns>
    protected static bool IsInvalidSize(Size<double> size)
    {
        return size.Width < 0 || size.Height < 0 ||
               Double.IsInfinity(size.Width) || Double.IsInfinity(size.Height) ||
               Double.IsNaN(size.Width) || Double.IsNaN(size.Height);
    }

    /// <summary>
    /// Ensures neither component of a <see cref="Size"/> is negative.
    /// </summary>
    /// <param name="size">The size.</param>
    /// <returns>The non-negative size.</returns>
    protected static Size<double> NonNegative(Size<double> size)
    {
        return new Size<double>(Math.Max(size.Width, 0), Math.Max(size.Height, 0));
    }

    // Every visual-children change names the components that entered or left, so the render cache splices the paint order
    // instead of walking the tree. Marked here, at the collection, because no caller can then forget.
    private void VisualChildrenCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Move)
        {
            RenderDirty.MarkStructural(this);
            return;
        }

        Detach(e.OldItems);
        Attach(e.NewItems);
    }

    private void Attach(System.Collections.IList visuals)
    {
        if (visuals == null) return;
        foreach (UIComponent visual in visuals)
        {
            visual.SetVisualParent(this);
            VisualTreeNotifications.RaiseAttached(visual);
        }
    }

    /// <summary>Gives up a child another parent has taken. A container that lays out its own collection overrides to drop it
    /// there too; not routed through <see cref="IContainer"/>, which holds the authored model.</summary>
    protected internal virtual void DisownVisualChild(IUIComponent child)
    {
        _visualChildren?.Remove(child);
    }

    private static void Detach(System.Collections.IList visuals)
    {
        if (visuals == null) return;
        foreach (UIComponent visual in visuals)
        {
            visual.SetVisualParent(null);
            VisualTreeNotifications.RaiseDetached(visual);
        }
    }

    private Rect _bounds;

    // Position + size of this element in its parent's space. A MOVE (position change, same size) does NOT touch
    // IsGeometryValid, but it DOES change where the element draws (its world transform), so it must bump the render
    // revision too - otherwise the clean-frame fast path would skip a frame in which a tile just moved.
    /// <summary>See <see cref="IUIComponent.IsRenderMotionNode"/>. Settable by the element that drives subtree-as-a-unit
    /// movement (a virtualizing items host under transform-only scroll).</summary>
    public bool IsRenderMotionNode { get; set; }

    public Rect Bounds
    {
        get => _bounds;
        set
        {
            if (_bounds == value) return;
            var sameSize = _bounds.Size == value.Size;
            _bounds = value;
            // A motion node that only moves rewrites one transform-table matrix and replays; a resize changes its own space,
            // so it takes the global mark.
            if (IsRenderMotionNode)
            {
                // Its slot is rewritten either way - the subtree beneath it is baked RELATIVE to this node, so without
                // the slot the whole subtree keeps drawing wherever the node used to be.
                VisualTreeNotifications.RaiseSubtreeMoved(this);
                // ...but a RESHAPE is not a move. The slot alone replays a recording made in this node's own space,
                // which is the same picture only while the space is: resizing one re-lays-out everything inside it, so
                // the subtree has to be baked again as well.
                if (!sameSize) VisualTreeNotifications.RaiseMoved(this);
            }
            else VisualTreeNotifications.RaiseMoved(this);   // a move: same content, new place
        }
    }

    public Rect ClipRectangle { get; internal set; }

    /// <summary>Narrow-phase hit test (see <see cref="IUIComponent.HitTestCore"/>). Default: anywhere inside the
    /// element's box - the hit-test walk already broad-phase-checked the bounds. Shapes override this with their real
    /// geometry so a click off the shape (but inside its bounding box) doesn't select it.</summary>
    public virtual bool HitTestCore(Vector2<double> localPoint) => true;

    /// <summary>Scroll every enclosing <see cref="IScrollViewer"/> the minimum needed to make this element visible (WPF's
    /// <c>BringIntoView</c>). Walks the visual tree from here outward, so nested viewers all scroll (innermost first).
    /// NOTE: this brings the CURRENTLY REALIZED element into view; under UI virtualization an item that has not been
    /// realized yet has no visual to scroll to - that requires the panel to first materialize it (a separate concern).</summary>
    public void BringIntoView()
    {
        for (IUIComponent node = VisualParent; node != null; node = node.VisualParent)
            (node as IScrollViewer)?.BringDescendantIntoView(this);
    }

    public Vector2<double> ClipPosition { get; set; }

    public IUIComponent VisualParent { get; private set; }

    /// <summary>See <see cref="IUIComponent.RenderParent"/>. Virtual so an Adorner - which lives outside the visual tree -
    /// can name the element whose space it draws in.</summary>
    public virtual IUIComponent RenderParent => VisualParent;

    /// <summary>See <see cref="IUIComponent.ClippedByRenderParent"/>. Content lives inside its parent's box; an adorner
    /// draws around its target and says so by overriding this.</summary>
    public virtual bool ClippedByRenderParent => true;

    /// <summary>See <see cref="IUIComponent.ClipsAdorners"/>. A box is not a viewport, so clipping children says nothing
    /// about adorners; the component that means "you may not draw past here" overrides this.</summary>
    public virtual bool ClipsAdorners => false;

    public IRootVisualComponent RootVisual { get; private set; }

    /// <summary>
    /// <c>true</c> when this component is its own visual root (e.g. a window). Allocation-free alternative to an
    /// <c>is IRootVisualComponent</c> check.
    /// </summary>
    public bool IsRootComponent => ReferenceEquals(RootVisual, this);

    private int _zIndex;

    /// <summary>Paint and hit-test order among siblings (higher is drawn later, hit first). The getter reads a field mirror,
    /// since every walk asks it of every child.</summary>
    public Int32 ZIndex
    {
        get => _zIndex;
        set => SetValue(ZIndexProperty, value);
    }

    private Transform _renderTransform;
    private Transform _layoutTransform;

    /// <summary>A field mirror like <see cref="ZIndex"/>: every <see cref="LocalTransform"/> reads it, and it is null on almost
    /// every element.</summary>
    public Transform RenderTransform
    {
        get => _renderTransform;
        set => SetValue(RenderTransformProperty, value);
    }

    public Transform LayoutTransform
    {
        get => _layoutTransform;
        set => SetValue(LayoutTransformProperty, value);
    }
    
    /// <summary>The point <see cref="RenderTransform"/> rotates and scales around, as a fraction of this element's size
    /// ((0.5,0.5) is the center); on the element because only it knows the size.</summary>
    public static readonly AdamantiumProperty RenderTransformOriginProperty = AdamantiumProperty.Register(
        nameof(RenderTransformOrigin), typeof(Vector2<double>), typeof(UIComponent),
        new PropertyMetadata(default(Vector2<double>), RenderTransformOriginChanged));

    public Vector2<double> RenderTransformOrigin
    {
        get => GetValue<Vector2<double>>(RenderTransformOriginProperty);
        set => SetValue(RenderTransformOriginProperty, value);
    }

    // Moving the origin MOVES the element (its composed transform changes) without changing a thing it draws - the same
    // fact a Transform reports when one of its own values changes, so it is announced the same way.
    private static void RenderTransformOriginChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is not UIComponent component) return;
        if (component.IsRenderMotionNode) VisualTreeNotifications.RaiseSubtreeMoved(component);
        else VisualTreeNotifications.RaiseMoved(component);
    }

    /// <summary>This element's transform in its PARENT's coordinate space: the render transform (local space, may be
    /// animating) followed by the layout offset that positions it inside its parent. The parent-relative part of
    /// <see cref="WorldTransform"/>, exposed so a frame-scoped consumer (the render pass) can compose world transforms
    /// top-down without re-walking to the root per node.</summary>
    public Matrix4x4F LocalTransform
    {
        get
        {
            var localTransform = Matrix4x4.CreateTranslation<float>((float)Bounds.Location.X, (float)Bounds.Location.Y, 0);
            var renderTransform = RenderTransform;
            if (renderTransform != null)
            {
                var matrix = renderTransform.Matrix.As<float>();

                // Apply the transform AROUND the render-transform origin: move that point to the local origin, transform,
                // move it back. Resolved from the element's CURRENT size, so the same template stays centered at any size.
                var origin = RenderTransformOrigin;
                if (origin.X != 0 || origin.Y != 0)
                {
                    var ox = (float)(origin.X * RenderSize.Width);
                    var oy = (float)(origin.Y * RenderSize.Height);
                    matrix = Matrix4x4.CreateTranslation<float>(-ox, -oy, 0) * matrix * Matrix4x4.CreateTranslation<float>(ox, oy, 0);
                }

                var shift = renderTransform.Shift;
                if (shift.X != 0 || shift.Y != 0)
                {
                    matrix *= Matrix4x4.CreateTranslation<float>((float)(shift.X * RenderSize.Width), (float)(shift.Y * RenderSize.Height), 0);
                }

                localTransform = matrix * localTransform;
            }

            // LayoutTransform is applied INNERMOST - to the content in its own (inner) space, before RenderTransform and
            // the layout offset - so the rendered content scales/rotates to fill the footprint that layout already
            // reserved for its bounding box (ArrangeCore set RenderSize to the inner size, Bounds to the outer one).
            var layoutTransform = LayoutTransform;
            if (layoutTransform != null)
            {
                var matrix = layoutTransform.Matrix.As<float>();

                // ...and then brought back to the corner of that box. Layout reserved a BOUNDING BOX, so the content has
                // to start where the box starts. Scaling about the origin lands there by itself, which is why this was
                // never missed; rotation does not - a quarter turn sends the content a full width to the left of the
                // space set aside for it (measured: drawn across -50..0 where the box was 0..50).
                var (offsetX, offsetY) = TopLeftOf(matrix, RenderSize);
                localTransform = matrix * Matrix4x4.CreateTranslation<float>((float)-offsetX, (float)-offsetY, 0) * localTransform;
            }

            return localTransform;
        }
    }

    /// <summary>The top-left corner of a rectangle of <paramref name="size"/> once <paramref name="matrix"/> has been
    /// applied to it - which is what has to be subtracted to bring the transformed content back to the origin of the
    /// box layout reserved for it. Only the two axes matter here; the four corners are checked because a rotation can
    /// put any of them leftmost.</summary>
    private static (double X, double Y) TopLeftOf(Matrix4x4F matrix, Size<double> size)
    {
        var w = size.Width;
        var h = size.Height;

        // The origin maps to itself for a linear transform, so it is one of the four and needs no arithmetic.
        var x = Math.Min(0, Math.Min(w * matrix.M11, Math.Min(h * matrix.M21, w * matrix.M11 + h * matrix.M21)));
        var y = Math.Min(0, Math.Min(w * matrix.M12, Math.Min(h * matrix.M22, w * matrix.M12 + h * matrix.M22)));

        return (x, y);
    }

    public virtual Matrix4x4F WorldTransform
    {
        // Composed live up the render-parent chain, since an animated ancestor must carry its subtree; the render pass memoizes
        // it per frame over the same chain.
        get => RenderParent != null ? LocalTransform * RenderParent.WorldTransform : LocalTransform;
    }

    public IEnumerable<IUIComponent> GetVisualDescendants()
    {
        foreach (var child in VisualChildren)
        {
            yield return child;
            foreach (var below in child.GetVisualDescendants())
            {
                yield return below;
            }
        }
    }

    private IReadOnlyCollection<IUIComponent> _visualChildrenView;

    /// <summary>The children as a read-only VIEW - made once, not per call. AsReadOnly takes a lock and allocates a fresh
    /// ReadOnlyCollection every time, and this property is read by every tree walk there is: the record's paint-order
    /// walk, layout, hit-testing, the subtree marks. The wrapper is a live view over the same collection, so one instance
    /// stays correct for the life of the element - there was never a reason to build a new one per read.</summary>
    public IReadOnlyCollection<IUIComponent> VisualChildren =>
        _visualChildren == null
            ? System.Array.Empty<IUIComponent>()
            : _visualChildrenView ??= _visualChildren.AsReadOnly();

    /// <summary>The children, BUILT on first access - so every existing writer keeps working unchanged. Built on demand
    /// because a LEAF never has any, and measured on a laid-out scene a third of all components are leaves. Code that only
    /// wants to KNOW whether there are children must read <see cref="VisualChildren"/> or the field: asking for this
    /// property is asking for a collection to exist.</summary>
    protected TrackingCollection<IUIComponent> VisualChildrenCollection
    {
        get
        {
            if (_visualChildren != null)
            {
                return _visualChildren;
            }

            _visualChildren = new TrackingCollection<IUIComponent>();
            _visualChildren.CollectionChanged += VisualChildrenCollectionChanged;
            return _visualChildren;
        }
    }

    private TrackingCollection<IUIComponent> _visualChildren;

    // Add/Remove need no mark of their own: the collection names every component that enters or leaves it
    // (VisualChildrenCollectionChanged), so no caller - here or anywhere else - can forget to.
    protected void AddVisualChild(IUIComponent child)
    {
        VisualChildrenCollection.Add(child);
    }

    protected void RemoveVisualChild(IUIComponent child)
    {
        _visualChildren?.Remove(child);
    }

    protected void RemoveVisualChildren()
    {
        _visualChildren?.Clear();
    }

    /// <summary>
    /// <c>true</c> while this component is connected to a visual root. Backed by <see cref="RootVisual"/> (set on
    /// attach, cleared on detach); a root component is seeded as its own <see cref="RootVisual"/>.
    /// </summary>
    public bool IsAttachedToVisualTree => RootVisual != null;

    // The control this element is the Content of - see ContentControl.IsLentContent.
    internal ContentControl ContentOwner { get; set; }

    /// <summary>Out of the tree on purpose and coming back, so nothing cached for it may be freed. Read off
    /// <see cref="FundamentalUIComponent.Lifecycle"/>; set through <see cref="ParkedSubtree"/>.</summary>
    public bool IsParked => Lifecycle == Core.VisualLifecycle.Parked;

    /// <summary>Draw this subtree once per matrix instead of once at its own place - see <see cref="IUIComponent.RenderClones"/>.
    /// A plain field, deliberately not a registered property: the draw walk reads it per group, per frame.</summary>
    public IReadOnlyList<Matrix4x4F> RenderClones { get; set; }

    /// <summary>How much later each copy plays the endless composited opacity animations it draws - see
    /// <see cref="IUIComponent.RenderCloneStagger"/>. Bindable; the getter reads a mirror, so the draw walk pays no lookup.</summary>
    public TimeSpan RenderCloneStagger
    {
        get => _renderCloneStagger;
        set => SetValue(RenderCloneStaggerProperty, value);
    }

    /// <summary>Which stagger step each copy takes - see <see cref="IUIComponent.RenderCloneSteps"/>. A plain field, set
    /// together with <see cref="RenderClones"/>.</summary>
    public IReadOnlyList<int> RenderCloneSteps { get; set; }

    /// <summary>See <see cref="IUIComponent.RenderScope"/>. Inherited from the parent at attach; a stage sets its own on
    /// the root of what it draws (<see cref="ClaimRenderScope"/>).</summary>
    public RenderDirtyScope RenderScope { get; private set; }

    private RenderDirtyScope _ownRenderScope;

    /// <summary>Declares that this subtree is drawn by a stage of its own, so its marks are that stage's rather than the
    /// window content's - a hovered menu item has no business making the content look for what changed in it. Applied to
    /// the subtree at once, since it is already up by the time a stage takes it.</summary>
    internal void ClaimRenderScope(RenderDirtyScope scope)
    {
        _ownRenderScope = scope;
        if (ReferenceEquals(RenderScope, scope)) return;

        RenderScope = scope;
        foreach (UIComponent child in VisualChildren) child.InheritRenderScope(scope);
    }

    private void InheritRenderScope(RenderDirtyScope scope)
    {
        if (_ownRenderScope != null) return;   // a stage of its own - it and everything under it keep theirs

        RenderScope = scope;
        foreach (UIComponent child in VisualChildren) child.InheritRenderScope(scope);
    }

    /// <summary>Quiet everything this element drives while it waits out of the tree. Removal already suspends what
    /// TRIGGERS run (DetachedFromVisualTree -> SuspendTriggerActions); animations are the half detachment does NOT stop,
    /// so a parked view would otherwise keep costing a frame forever - see animation-lifecycle-detach-leak.</summary>
    internal void SuspendForPark()
    {
        // ONE pass over what is actually running, not a Cancel per node: a parked page has a thousand realized rows and
        // almost none of them animate, so asking each one cost O(rows x running) for nothing. Measured on the Layout tab
        // at the smallest tile - it ate the whole gain of keeping the view.
        Core.Media.Animation.AnimationManager.CancelSubtree(this);
    }

    protected void SetVisualParent(IUIComponent parent)
    {
        if (VisualParent == parent)
        {
            return;
        }

        var old = VisualParent;

        // A new parent takes it off the old one, as SetParent does for the logical tree; two parents would both lay it out.
        if (old != null && parent != null) (old as UIComponent)?.DisownVisualChild(this);

        VisualParent = parent;
        if (ShownIn != null && !ReferenceEquals(ShownIn, parent)) ShowIn(null);
        OnVisualParentReplaced();

        if (IsAttachedToVisualTree)
        {
            var e = new VisualTreeAttachmentEventArgs(RootVisual, this);
            DetachedFromVisualTree(e);
        }
        else if (!IsParked && parent is null or UIComponent { IsAttachedToVisualTree: false, RenderAttachmentsReleased: true })
        {
            _droppedUnshown = true;
            ReleaseRenderAttachmentsOfSubtree();
        }
        else if (_droppedUnshown && parent?.IsAttachedToVisualTree == false && parent is not IRootVisualComponent)
        {
            _droppedUnshown = false;
            TakeBackRenderAttachmentsOfSubtree();
        }

        if (VisualParent is IRootVisualComponent || VisualParent?.IsAttachedToVisualTree == true)
        {
            var root = VisualParent as IRootVisualComponent ?? VisualParent.RootVisual;
            var e = new VisualTreeAttachmentEventArgs(root, this);
            AttachedToVisualTree(e);
        }

        if (old == null && parent != null)
        {
            LayoutManager.HandOver(this);
        }

        OnVisualParentChanged(old, parent);
    }

    // A part dropped from a tree not shown yet - a view built off the loop thread builds some of its parts anew - is told of
    // no detach, and the brushes it drew with would hold it, and the whole view by its parents. Nor does it take any under a
    // parent that let go. Given another parent not shown, it takes them back; shown, it takes them as it attaches.
    private bool _droppedUnshown;

    private void TakeBackRenderAttachmentsOfSubtree()
    {
        TakeBackRenderAttachments();
        if (_visualChildren == null) return;

        foreach (var child in _visualChildren)
        {
            (child as UIComponent)?.TakeBackRenderAttachmentsOfSubtree();
        }
    }

    private void ReleaseRenderAttachmentsOfSubtree()
    {
        ReleaseRenderAttachments();
        if (_visualChildren == null) return;

        foreach (var child in _visualChildren)
        {
            (child as UIComponent)?.ReleaseRenderAttachmentsOfSubtree();
        }
    }

    private void AttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        // Back in the tree, so alive again; a parked subtree stays parked until ParkedSubtree.Unpark.
        if (!IsParked) Revive();

        _droppedUnshown = false;
        RootVisual = e.Root;
        // Inherited down the subtree, so every node inside overlay content answers with the same owner. Null in the main
        // tree, where the visual root owns layout as it always did.
        LayoutRoot = _isLayoutBoundary ? this : (VisualParent as UIComponent)?.LayoutRoot;

        MarkStaleIfItMissedASwap();
        if (!IsStyleApplied) LayoutManager.For(this).InvalidateStyle(this);

        // ...and the same for the STAGE that draws it: a subtree a stage has claimed keeps its own marks, everything
        // else marks the window content. Inherited rather than searched for, because a mark must not walk anything - it
        // happens thousands of times in a frame that scrolls.
        RenderScope = _ownRenderScope ?? (VisualParent as UIComponent)?.RenderScope;

        // Units freed while detached are rebuilt on return; a parked subtree kept its units, so it is not re-recorded.
        if (!IsParked) InvalidateRender(false);

        // ...and the values that DRAW it: a brush keeps every element painting with it subscribed, and leaving gave
        // that up (see AdamantiumComponent.ReleaseRenderAttachments). Take it back before anything asks to be painted.
        TakeRenderAttachments();

        // Back on screen: whatever its triggers had running before it left starts again, at the phase it stopped on.
        ResumeTriggerActions();

        // ...and what was asked for while it was NOT in the tree at all - a spinner started by a trigger inside a view
        // built off the loop thread - runs now, because now there is something to animate.
        Core.Media.Animation.AnimationManager.StartDeferred(this);

        OnAttachedToVisualTree(e);

        // Out of every window when the language changed, it missed the walk: it reads the language on the next pass.
        if (MissedALanguage) LayoutManager.For(this).InvalidateLanguage(this);

        AttachedToVisualTreeEvent?.Invoke(this, e);

        // TODO: check if we need to call AttachedToVisualTree in chain
        if (VisualChildren.Count > 0)
        {
            foreach (var uiComponent in VisualChildren)
            {
                // An EMPTY slot is skipped: a handler above may have restructured the tree under this walk.
                if (uiComponent is not UIComponent visual) continue;
                visual.AttachedToVisualTree(e);
            }
        }
    }

    private void DetachedFromVisualTree(VisualTreeAttachmentEventArgs e, bool isSubtreeRoot = true)
    {
        // The renderer withdraws a departed control here, where detaching happens on every route; once per subtree.
        if (isSubtreeRoot)
        {
            Core.RenderDirty.MarkDetached(this);
        }

        // Clear the root link so IsAttachedToVisualTree (=> RootVisual != null) flips to false for this subtree.
        RootVisual = null;
        LayoutRoot = null;
        _isLayoutBoundary = false;

        // Off screen: nothing it drives should keep costing a frame. A looping loading pulse is the case that made this
        // necessary - see FundamentalUIComponent.SuspendTriggerActions.
        SuspendTriggerActions();

        // ...and nothing should keep HOLDING it. A brush this element drew with owns a map of its owners, and a theme
        // brush outlives every element that ever used it - so an element that leaves without giving the link up is
        // retained for the life of the application. This is the seam that gave up the leak; see
        // AdamantiumComponent.ReleaseRenderAttachments.
        ReleaseRenderAttachments();

        OnDetachedFromVisualTree(e);
        DetachedFromVisualTreeEvent?.Invoke(this, e);

        // Backwards, by index, skipping empties: a handler above may have restructured the tree under this walk.
        for (var i = (_visualChildren?.Count ?? 0) - 1; i >= 0; i--)
        {
            if (i >= _visualChildren.Count) continue;
            if (_visualChildren[i] is UIComponent visual) visual.DetachedFromVisualTree(e, false);
        }
    }

    /// <summary>Joins a subtree with no visual parent, such as popup content, to a root. <paramref name="ownsLayout"/> makes it
    /// its own <see cref="LayoutRoot"/> with a manager of its own.</summary>
    internal void AttachToRoot(IRootVisualComponent root, bool ownsLayout = false)
    {
        if (root == null || ReferenceEquals(RootVisual, root)) return;

        _isLayoutBoundary = ownsLayout;
        AttachedToVisualTree(new VisualTreeAttachmentEventArgs(root, this));
    }

    internal void DetachFromRoot()
    {
        if (RootVisual == null) return;

        DetachedFromVisualTree(new VisualTreeAttachmentEventArgs(RootVisual, this));
    }

    private bool _isLayoutBoundary;

    public IUIComponent LayoutRoot { get; private set; }

    protected virtual void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {

    }

    protected virtual void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
         
    }

    private protected virtual void OnVisualParentReplaced()
    {
    }

    internal int VisualChildCount => _visualChildren?.Count ?? 0;

    internal IUIComponent VisualChildAt(int index) => _visualChildren[index];

    protected void OnVisualParentChanged(IUIComponent oldParent, IUIComponent newParent)
    {
        VisualParentChanged?.Invoke(this, new VisualParentChangedEventArgs(oldParent, newParent));
    }

    protected virtual void OnRender(IDrawingContext context)
    {
    }

    protected virtual void OnRenderCompleted()
    {
    }

    /// <summary>What to press to reach the element, as automation reads it: a key tip the library of controls gives it
    /// is written into it.</summary>
    internal static readonly AdamantiumProperty AutomationAccessKeyProperty = AdamantiumProperty.RegisterAttached(
        "AutomationAccessKey", typeof(string), typeof(AdamantiumComponent), new PropertyMetadata(null));

    /// <summary>The text automation reads as the label of the control this element is in: none unless it shows
    /// text.</summary>
    protected internal virtual string AutomationLabel => null;

    /// <summary>Adds the automation peers of what it holds in an order of its own - a list's groups as they read -
    /// and says whether it did; false leaves them to be taken in the order of its children.</summary>
    protected internal virtual bool CollectAutomationPeers(List<AutomationPeer> into) => false;

    /// <summary>This element's description for automation, made on first request. Null for an element automation looks
    /// through, such as a panel or a border - unless it was given an automation id, a name or a label, which makes it a
    /// group of what it holds.</summary>
    public AutomationPeer GetAutomationPeer()
    {
        if (!_automationPeerMade)
        {
            _automationPeer = OnCreateAutomationPeer() ??
                              (!string.IsNullOrEmpty(AutomationProperties.GetAutomationId(this)) ||
                               AutomationProperties.GetName(this) != null || AutomationProperties.GetLabeledBy(this) != null
                                  ? new Automation.GroupAutomationPeer(this)
                                  : null);
            _automationPeerMade = true;
        }

        return _automationPeer;
    }

    /// <summary>The peer already made for this element; null while automation has not asked for it.</summary>
    public AutomationPeer FindAutomationPeer() => _automationPeer;

    /// <summary>Makes the peer that describes this element to automation. Null, the default, leaves the element out: its
    /// children belong to the nearest ancestor that has one.</summary>
    protected virtual AutomationPeer OnCreateAutomationPeer() => null;
}