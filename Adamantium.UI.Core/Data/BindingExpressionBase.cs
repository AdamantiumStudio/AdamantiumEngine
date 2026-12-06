using System;
using System.Globalization;
using Adamantium.Localization;
using Adamantium.UI.Core.Diagnostics;
using Adamantium.UI.Core.Localization;
using Adamantium.UI.Core.Resources;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Data;

public abstract class BindingExpressionBase
{
   public virtual bool HasError { get; protected set; }

   /// <summary>Whether the binding found its source and path property, as opposed to reading null from it. True for
   /// bindings without a path.</summary>
   public virtual bool IsResolved => true;

   public virtual bool HasValidationError { get; protected set; }

   public bool IsDirty { get; set; }

   public BindingBase BindingBase { get; internal set;}

   public BindingStatus Status { get; internal set; }

   /// <summary>Why the binding does not work - the message <see cref="Diagnostics.BindingTrace"/> reports; null while it
   /// works.</summary>
   public string Failure { get; private set; }

   /// <summary>Whether <see cref="Diagnostics.BindingTrace"/> is trying the binding once more: a failure then is the
   /// answer it waits for, not a new suspect.</summary>
   internal bool IsRetrying { get; set; }

   /// <summary>Where the binding stands, as a failure names it: the property it writes, or - a producer - what reads it.
   /// </summary>
   internal string Place => TargetProperty != null
      ? $"{Target?.GetType().Name}.{TargetProperty.Name}"
      : $"{Target?.GetType().Name} (read by a trigger or another binding)";

   internal void Fail(string message)
   {
      Status = BindingStatus.PathError;
      Failure = message;
      BindingTrace.Suspect(this, message);
   }

   internal virtual void Retry()
   {
      EstablishConnection();
   }

   /// <summary>What the binding writes to. Any component with the property system, NOT only a tree element: a Transform
   /// is an AdamantiumComponent that carries animatable properties but sits outside the logical tree, and refusing to
   /// bind it made <c>&lt;Transform ScaleX="{Binding Zoom}"/&gt;</c> - the obvious markup - impossible. It reaches a
   /// DataContext through its InheritanceParent, which is what <see cref="DataContextSource"/> walks.</summary>
   public IAdamantiumComponent Target { get; set; }

   /// <summary>The nearest tree element at or above <see cref="Target"/> - the thing that actually has a DataContext to
   /// bind against, and the anchor for ElementName/ancestor lookups.</summary>
   public IFundamentalUIComponent DataContextSource => NearestElement(Target);

   internal static IFundamentalUIComponent NearestElement(IAdamantiumComponent component)
   {
      for (var node = component; node != null; node = node.InheritanceParent)
         if (node is IFundamentalUIComponent element) return element;

      return null;
   }

   public AdamantiumProperty TargetProperty { get; set; }

   /// <summary>Whether this feeds a binding of its element's own DataContext - a MultiBinding's child - and so reads the
   /// DataContext the element inherits, not the one it is making.</summary>
   internal bool FeedsDataContext { get; set; }

   /// <summary>Whether the value read is the one the element inherits: a binding of its DataContext, or a child of one.
   /// </summary>
   internal bool ReadsInheritedContext => FeedsDataContext || TargetProperty == FundamentalUIComponent.DataContextProperty;

   internal ValuePriority Priority { get; set; } = ValuePriority.Binding;

   internal Style OwnerStyle { get; set; }

   internal object TriggerToken { get; set; }

   protected void WriteTarget(object value)
   {
      if (OwnerStyle != null)
      {
         Target.SetStyleValue(TargetProperty, value, OwnerStyle);
      }
      else if (TriggerToken != null)
      {
         Target.SetTriggerValue(TargetProperty, value, TriggerToken);
      }
      else
      {
         Target.SetValue(TargetProperty, value, Priority);
      }
   }

   private Resources.ResourceReference _substituteFor;
   private object _substitute;
   private IUIComponent _substituteAnchor;

   /// <summary>A FallbackValue or TargetNullValue as the target gets it: a <c>{ResourceReference}</c> is looked up from
   /// the target - its own and its ancestors' resources, then the theme's - as a <c>{ResourceReference}</c> set on the
   /// target is: once, again when the target enters the tree (markup binds an element before adding it to its parent)
   /// and when its theme scope changes; anything else is itself. A resource nowhere to be found is null.</summary>
   internal object Substitute(object value)
   {
      if (value is not Resources.ResourceReference reference)
      {
         return value;
      }

      if (ReferenceEquals(_substituteFor, reference))
      {
         return _substitute;
      }

      var resources = UIAppContext.Current?.ResourceManager;
      _substituteFor = reference;
      _substitute = Target is IFundamentalUIComponent element
         ? resources?.FindResource(element, reference.Name)
         : resources?.FindResource(reference.Name);
      if (_substituteAnchor == null && Target is IUIComponent { IsAttachedToVisualTree: false } visual)
      {
         _substituteAnchor = visual;
         visual.AttachedToVisualTreeEvent += OnSubstituteAnchorAttached;
      }

      return _substitute;
   }

   /// <summary>Looks the resources this binding falls back on up again - its target's theme scope changed - and shows
   /// what it finds; a binding that falls back on none is left alone.</summary>
   internal void ResolveSubstitutesAgain()
   {
      if (_substituteFor == null)
      {
         return;
      }

      _substituteFor = null;
      _substitute = null;
      ShowAgain();
   }

   /// <summary>Shows the value again, its fallbacks looked up anew.</summary>
   private protected virtual void ShowAgain() => UpdateTarget();

   private void OnSubstituteAnchorAttached(object sender, VisualTreeAttachmentEventArgs e)
   {
      _substituteAnchor.AttachedToVisualTreeEvent -= OnSubstituteAnchorAttached;
      _substituteAnchor = null;
      ResolveSubstitutesAgain();
   }

   protected T WritingHere<T>(T inner) where T : BindingExpressionBase
   {
      inner.Priority = Priority;
      inner.OwnerStyle = OwnerStyle;
      inner.TriggerToken = TriggerToken;
      return inner;
   }

   /// <summary>For an expression that reads through <paramref name="inner"/>: a producer of its own - a trigger's
   /// condition, a MultiBinding's input - produces what the inner one does, as it does.</summary>
   private protected T PassingValueOn<T>(T inner) where T : BindingExpressionBase
   {
      if (TargetProperty == null)
      {
         inner.ValueChanged += PassOn;
      }

      return inner;
   }

   private void PassOn(BindingExpressionBase inner)
   {
      ProducedValue = inner.ProducedValue;
      RaiseValueChanged();
   }

   /// <summary>Whether the source property carries a value WRITTEN INTO IT, as against one arriving from a style, a
   /// trigger or the type's own default. False where the expression cannot tell, which is the safe answer: a panel
   /// then offers no undo rather than an undo that takes away something nobody wrote.</summary>
   public virtual bool IsSourceEdited => false;

   /// <summary>Drops that written value, so whatever the object would hold without it comes back - the theme's brush,
   /// the style's size, the property's own default. False where there is nothing to drop.</summary>
   public virtual bool ResetSource() => false;

   /// <summary>What the SOURCE will take, where the expression has resolved a property to write back to. The DECLARED
   /// type and not the type of what is in it: a property typed <c>Brush</c> holding a solid color takes a picture
   /// just as well, and anything deciding what fits by asking the value it is replacing would refuse every kind but
   /// the one already there. Null where the expression has nothing to write back to.</summary>
   public virtual Type SourceType => null;

   /// <summary>Whether a value written back would reach the source: false for a property with no public setter, which
   /// is the object's own to change. True where the expression cannot tell, and decides when it writes.</summary>
   public virtual bool IsSourceWritable => true;

   /// <summary>The object a value written back sets a property of: the source property's owner - for a path ending inside
   /// a struct, the object holding that struct. Null where the expression has nothing to write back to.</summary>
   public virtual object WrittenObject => null;

   /// <summary>The property of <see cref="WrittenObject"/> a value written back sets.</summary>
   public virtual string WrittenProperty => null;

   // The value this expression currently produces (after its own converter, before any target-type coercion). It
   // matters only when the expression is a CHILD of a MultiBinding: its value feeds the parent's converter instead
   // of driving a target property. A top-level expression (TargetProperty != null) pushes straight to the target.
   public object ProducedValue { get; protected set; }

   /// <summary>Whether what this expression produces is read as text - a phrase's key or argument, a resource key - so
   /// the binding's <see cref="BindingBase.StringFormat"/> applies to it. A trigger's condition and a MultiBinding's
   /// input keep the raw value, which is what they compare.</summary>
   public bool ProducesText { get; set; }

   // Raised when ProducedValue changes so a parent MultiBindingExpression can recombine. This is what makes
   // multibinding-inside-multibinding work: expressions nest as producers and bubble changes upward.
   public event Action<BindingExpressionBase> ValueChanged;

   protected void RaiseValueChanged() => ValueChanged?.Invoke(this);

   public virtual void UpdateSource()
   { }

   public virtual void UpdateTarget()
   { }

   /// <summary>Whether a change of the value waits for the flush, as against only something about it - its errors.
   /// </summary>
   private protected bool ValuePending;

   /// <summary>Whether this runs on the UI's thread - the loop's, or any while no loop has claimed one. A source living on
   /// another thread tells its changes there, and the target is the UI's to change.</summary>
   private protected static bool OnUiThread => !LoopSignal.IsClaimed || LoopSignal.IsLoopThread;

   /// <summary>A property of a color, or of a color that may be none: a resource brush gives it the brush's color.
   /// </summary>
   private protected static bool TakesColor(Type type) =>
      type == typeof(Mathematics.Color) || Nullable.GetUnderlyingType(type) == typeof(Mathematics.Color);

   /// <summary>The color a solid brush paints: its color, its opacity in the alpha.</summary>
   private protected static Mathematics.Color ColorOf(Media.SolidColorBrush brush)
   {
      var color = brush.Color;
      var alpha = (byte)Math.Clamp(Math.Round(color.A * brush.Opacity), 0, 255);
      return new Mathematics.Color(color.R, color.G, color.B, alpha);
   }

   // F2: queue this expression for the once-per-frame coalesced flush instead of pushing synchronously - unless the
   // binding opted into immediate application (a side-effect binding). Used for RUNTIME source changes; the initial
   // connect push stays synchronous.
   protected void ScheduleUpdate()
   {
      ValuePending = true;
      // Only a TOP-LEVEL binding (one that writes to a UI target) is batched. A producer (TargetProperty == null, a
      // MultiBinding child) feeds its parent synchronously - it's combinator plumbing, not a target write, and is also
      // exercised in isolation with no frame to flush it. IsImmediate opts a side-effect binding back to synchronous -
      // on the UI's thread only: a change told on another goes through the flush, which the UI's thread runs.
      if (TargetProperty == null || (BindingBase?.IsImmediate == true && OnUiThread))
         ApplyPending();
      else
         BindingUpdateQueue.Enqueue(this);
   }

   // F2: apply the pending (coalesced) update - reads the CURRENT source value and pushes it to the target. Called by
   // the per-frame BindingUpdateQueue flush; reading the latest value is what makes N source changes collapse to one.
   internal virtual void ApplyPending() => UpdateTarget();

   internal CultureInfo FormatCulture => Languages.CultureFor(BindingBase?.Culture);

   internal virtual void OnLanguageChanged() => ScheduleUpdate();

   public abstract void EstablishConnection();
   public abstract void CloseConnection();

   // Lenient coercion: keeps the raw value when it can't be made to fit (used writing back to source).
   internal static object Coerce(object value, Type targetType)
      => TryCoerce(value, targetType, out var result) ? result : value;

   // Strict: false (result=null) when the value can't be made to fit, so the caller skips the assignment instead of
   // pushing something that would throw.
   /// <summary>Whether a property of this type has a null to be put back into it. A reference type and a Nullable&lt;T&gt;
   /// do; a bare value type does not, and handing one a null leaves a slot that reads as (double)null.</summary>
   internal static bool CanHoldNothing(Type type)
      => type is not { IsValueType: true } || Nullable.GetUnderlyingType(type) != null;

   internal static bool TryCoerce(object value, Type targetType, out object result, CultureInfo culture = null)
   {
      result = value;
      if (value == null || targetType == null || targetType.IsInstanceOfType(value)) return true;
      culture ??= Languages.Culture;
      if (targetType == typeof(string))
      {
         result = value is IFormattable formattable ? formattable.ToString(null, culture) : value.ToString();
         return true;
      }

      try
      {
         result = Convert.ChangeType(value, Nullable.GetUnderlyingType(targetType) ?? targetType, culture);
         return true;
      }
      catch
      {
         // What Convert.ChangeType cannot place still converts through the engine's TypeParser - the SAME conversion the
         // markup compiler runs, so a bound value and an authored attribute land alike (a string -> Brush/Geometry, a
         // double -> GridLength).
         var parsed = TypeCastFactory.CastFromString(value, targetType);
         if (parsed != AdamantiumProperty.UnsetValue)
         {
            result = parsed;
            return true;
         }

         result = null;
         return false;
      }
   }
}
