using System;
using System.Collections.Concurrent;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using Adamantium.MVVM;
using Adamantium.UI.Core.Diagnostics;
using Adamantium.UI.Core.Dispatcher;
using Adamantium.UI.Core.Localization;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Core.Data;

/// <summary>A live <c>{Binding}</c> from <see cref="Binding.Source"/> or the DataContext through a dotted path to a target
/// property. With no target property it runs as a producer for a <see cref="MultiBinding"/>.</summary>
public class BindingExpression : BindingExpressionBase
{
   public object ResolvedSource { get; private set; }
   public string SourcePropertyName { get; private set; }

   /// <inheritdoc/>
   public override bool IsResolved => ResolvedSource != null && (_bindToSource || _source != null || _leaf != null);

   /// <inheritdoc/>
   public override Type SourceType => _leaf?.ValueType ?? _source?.ValueType;

   /// <inheritdoc/>
   // A setter that is not public is the object's own, as in WPF: written back, it would change state nobody else may set.
   public override bool IsSourceWritable => _leaf?.CanWrite ?? _source is { CanWrite: true };

   /// <inheritdoc/>
   public override object WrittenObject => _bindToSource ? null : ObjectWritten(out _);

   /// <inheritdoc/>
   public override string WrittenProperty
   {
      get
      {
         if (_bindToSource)
            return null;

         ObjectWritten(out var property);
         return property;
      }
   }

   /// <inheritdoc/>
   public override bool IsSourceEdited
   {
      get
      {
         var (component, property) = SourceSlot();

         return property != null && (component.IsSet(property, ValuePriority.Local) || HoldsWrittenCurrentValue(component, property));
      }
   }

   /// <inheritdoc/>
   public override bool ResetSource()
   {
      var (component, property) = SourceSlot();
      // A read-only source is its owner's to set back, as it is to write.
      if (property == null || property.ReadOnly) return false;

      component.ClearValue(property);
      if (HoldsWrittenCurrentValue(component, property))
      {
         component.ClearValue(property, ValuePriority.Binding);
      }

      return true;
   }

   private static bool HoldsWrittenCurrentValue(AdamantiumComponent component, AdamantiumProperty property)
   {
      return component.IsSet(property, ValuePriority.Binding) && BindingEngine.GetBindingExpression(component, property) == null;
   }

   // The property system's own slot behind the path, where there is one. A plain object's property has none - there is
   // nothing there that knows what "untouched" means - and the answer is then nothing.
   private (AdamantiumComponent Component, AdamantiumProperty Property) SourceSlot()
   {
      // A path ending inside a struct has no slot of its own: the slot belongs to the WHOLE value, and putting one
      // number back by clearing all of them is not what the line says it does.
      if (_leaf != null) return (null, null);
      if (ResolvedSource is not AdamantiumComponent component || SourcePropertyName == null) return (null, null);

      return (component, component.GetProperty(SourcePropertyName));
   }

   private static readonly PropertyChangedEventArgs ItemsChangedArgs = new(PathSegments.ItemsChanged);

   private PropertyAccessor _source;
   private bool _bindToSource;   // empty path ({Binding}, {Binding ElementName=x}) -> the value IS the resolved source object
   private INotifyPropertyChanged _observed;
   private INotifyCollectionChanged _observedItems;   // a path ending in an index: the collection it indexes
   private AdamantiumComponent _observedComponent;   // element source ({ElementName}) - observed via AdamantiumProperty changes, not INPC
   private string[] _segments;   // cached Binding.Path split into its steps, computed once (path is fixed per expression)
   private List<(object Owner, string Segment)> _passed;
   private bool _reconnectPending;
   private bool _writingTarget;
   private bool _targetMoved;
   private IUIComponent _awaitingAttach;
   private IFundamentalUIComponent _contextOwner;
   private bool _sourceAhead;
   private object _syncedSource;
   private object _lastRead;

   // A PATH THAT ENDS INSIDE A STRUCT (`Offset.X`, `Bounds.X`): the walk reaches a box - a copy made on the way - so a
   // read is frozen at the moment the path resolved and a write lands in the copy and is dropped, both silently. Such
   // a path is therefore walked fresh on every read and written back UP, and it is watched at the object the path
   // STARTS at, by its first segment: the box has nothing to announce.
   private PropertyAccessor _leaf;      // set only for a struct-ended path; the fast path leaves it null
   private object[] _boxes;   // what each segment was read from, reused between walks

   // A SOURCE ON ANOTHER THREAD (Binding.WorkOnSourceThread): what is written back waits here for that thread, the latest
   // value only, and one update at a time is handed to it.
   private readonly object _sourceWriteGate = new();
   private PendingSourceWrite _sourceWrite;
   private Action _writeOnSourceThread;
   private object[] _sourceBoxes;
   private volatile bool _sourceWriteHanded;
   private volatile bool _writingOnSourceThread;

   // The source read on the UI's thread while a write of ours waited for its thread: what was read is from before it.
   private volatile bool _readBeforeWrite;

   // The source told a change on its own thread: what it means for the path is worked out in the flush, on the UI's.
   private volatile bool _changedElsewhere;

   // Whether this follows the language for the text a target of any content was given.
   private bool _saysText;

   public Binding Binding { get; set; }
   public BindingMode Mode { get; set; }

   private bool IsProducer => TargetProperty == null;

   // A binding that never writes its target - one to the source only - has no words to say again.
   private bool FollowsCulture => Mode != BindingMode.OneWayToSource &&
      (!string.IsNullOrEmpty(BindingBase.StringFormat) || Binding.Converter != null || BindingBase.Culture != null ||
       TargetProperty.PropertyType == typeof(string));

   public BindingExpression(IAdamantiumComponent target, AdamantiumProperty targetProperty, BindingBase bindingBase)
   {
      Target = target;
      TargetProperty = targetProperty;
      BindingBase = bindingBase;
      Binding = (Binding)bindingBase;

      // Default means "whatever this PROPERTY says" (PropertyMetadataOptions.BindsTwoWayByDefault). Read HERE because
      // nothing else read it: the metadata carried DefaultBindingMode for 67 properties and no expression ever asked,
      // so every {Binding} without an explicit Mode was silently one-way.
      // A producer (a trigger's condition, a MultiBinding child) has no target property to ask, and stays as written.
      Mode = Binding.Mode == BindingMode.Default && target != null && targetProperty != null
         ? targetProperty.GetDefaultMetadata(target.GetType()).DefaultBindingMode
         : Binding.Mode;
   }

   public BindingExpression(IAdamantiumComponent target, string targetPropertyName, BindingBase bindingBase)
      : this(target, target.GetProperty(targetPropertyName), bindingBase)
   {
   }

   // The single place that turns a BindingBase into a live, connected expression; each kind of binding makes its own.
   public static BindingExpressionBase CreateBindingExpression(IAdamantiumComponent target,
      AdamantiumProperty targetProperty, BindingBase bindingBase)
   {
      var expression = bindingBase.CreateExpression(target, targetProperty);
      expression.EstablishConnection();
      return expression;
   }

   public static BindingExpressionBase CreateBindingExpression(IAdamantiumComponent target,
      string targetPropertyName, BindingBase bindingBase)
      => CreateBindingExpression(target, target.GetProperty(targetPropertyName), bindingBase);

   public override void EstablishConnection()
   {
      if (!IsProducer && FollowsCulture)
      {
         LanguageFollowers.Follow(this);
      }

      // A change waiting was made for the source held until now: written there before another is resolved.
      WriteWhatWaits();
      // Re-resolve against the (possibly new) DataContext BEFORE touching subscriptions.
      var previousObserved = _observed;
      UnwatchPassed();
      ResolveSource();
      var newObserved = ResolvedSource as INotifyPropertyChanged;

      // Same source object (a shared sub-view-model): keep the subscription, since re-subscribing on a busy source is
      // O(subscribers) per rebind.
      if (ReferenceEquals(newObserved, previousObserved) && previousObserved != null)
      {
         WatchPassed();
         WatchErrors();

         // The target already holds this value, so skip the re-push; a producer still republishes for its parent.
         if (IsProducer) Refresh();
         return;
      }

      // Source object genuinely changed: tear down the old subscription and establish the new one.
      ReleaseSource();

      // OneWayToSource: the flow is TARGET -> SOURCE only. Never observe or push the source; write its initial value from
      // the target, then update it whenever the target changes (a target with a read-only/private-set property that can't
      // be bound TwoWay - e.g. reading a control's SelectedItem out into a view-model).
      if (Mode == BindingMode.OneWayToSource && !IsProducer)
      {
         UpdateSource();
         if (Target != null) Target.PropertyChanged += OnTargetPropertyChanged;
         WatchFocus();
         WatchPassed();
         WatchErrors();
         return;
      }

      Refresh();                    // initial push (or produce)
      if (newObserved != null)
      {
         _observed = newObserved;
         SharedSourceRegistry.Subscribe(newObserved, this);   // one shared subscription per source, O(1) add (see SharedSourceRegistry)
      }
      // A path ending in an index ({Binding Hours[0]}) changes when the collection's items do; most collections say so
      // only through CollectionChanged.
      if (ResolvedSource is INotifyCollectionChanged items && PathSegments.IsIndex(SourcePropertyName))
      {
         _observedItems = items;
         SharedSourceRegistry.SubscribeItems(items, this);
      }
      // Element source ({ElementName}): a UI element does not implement INotifyPropertyChanged - its properties change
      // through the AdamantiumProperty system. Observe THAT so source->target updates flow (a wheel-zoom moving a slider
      // bound to ZoomBox.ScaleX, a value readout, ...). Not shared (element bindings aren't the virtualized-list hot path).
      if (newObserved == null && ResolvedSource is AdamantiumComponent component)
      {
         _observedComponent = component;
         component.PropertyChanged += OnSourceComponentChanged;
      }
      if (Mode == BindingMode.TwoWay && !IsProducer && Target != null)
         Target.PropertyChanged += OnTargetPropertyChanged;
      WatchFocus();
      WatchPassed();
      WatchErrors();
   }

   public override void CloseConnection()
   {
      // A change still waiting is the source's being let go, written while it is still the one held.
      WriteWhatWaits();
      StopDelay();
      LanguageFollowers.Unfollow(this);
      _saysText = false;
      UnwatchErrors();
      UnwatchPassed();
      _passed?.Clear();
      StopAwaitingAttach();
      WatchContextOwner(null);
      ReleaseSource();
   }

   private INotifyDataErrorInfo _errorSource;
   private string _errorProperty;
   private bool _errorsPending;

   private void WatchErrors()
   {
      var source = !IsProducer && Target is AdamantiumComponent ? ResolvedSource as INotifyDataErrorInfo : null;
      if (!ReferenceEquals(source, _errorSource))
      {
         if (_errorSource != null) SharedSourceRegistry.UnsubscribeErrors(_errorSource, this);
         _errorSource = source;
         if (_errorSource != null) SharedSourceRegistry.SubscribeErrors(_errorSource, this);
      }

      _errorProperty = source != null ? SourcePropertyName : null;
      ShowErrors();
   }

   private void UnwatchErrors()
   {
      if (_errorSource != null)
      {
         SharedSourceRegistry.UnsubscribeErrors(_errorSource, this);
         _errorSource = null;
      }

      _errorProperty = null;
      ShowErrors();
   }

   // Called by SharedSourceRegistry. Only the errors are read again: the value the target holds - typed and not yet
   // written back, say - is left alone.
   internal void OnSourceErrorsChanged(object sender, DataErrorsChangedEventArgs e)
   {
      if (!string.IsNullOrEmpty(e.PropertyName) && e.PropertyName != _errorProperty) return;

      _errorsPending = true;
      if (BindingBase?.IsImmediate == true && OnUiThread)
         ApplyPending();
      else
         BindingUpdateQueue.Enqueue(this);
   }

   private void ShowErrors()
   {
      if (Target is not AdamantiumComponent element || (_errorSource == null && !HasValidationError)) return;

      List<string> errors = null;
      if (_errorSource is { HasErrors: true } && _errorProperty != null && _errorSource.GetErrors(_errorProperty) is { } said)
      {
         foreach (var error in said)
         {
            if (error?.ToString() is { Length: > 0 } text) (errors ??= []).Add(text);
         }
      }

      if (errors == null && !HasValidationError) return;

      HasValidationError = errors != null;
      Validation.Set(element, this, (IReadOnlyList<string>)errors ?? Array.Empty<string>());
   }

   private object ContextRoot()
   {
      var element = DataContextSource;
      if (element == null || !ReferenceEquals(element, Target) || !ReadsInheritedContext)
      {
         return element?.DataContext;
      }

      WatchContextOwner(NearestElement(element.InheritanceParent));
      return _contextOwner?.DataContext;
   }

   private void WatchContextOwner(IFundamentalUIComponent owner)
   {
      if (ReferenceEquals(owner, _contextOwner))
      {
         return;
      }

      if (_contextOwner != null)
      {
         _contextOwner.DataContextChanged -= OnContextOwnerChanged;
      }

      _contextOwner = owner;
      if (_contextOwner != null)
      {
         _contextOwner.DataContextChanged += OnContextOwnerChanged;
      }
   }

   private void OnContextOwnerChanged(object sender, AdamantiumPropertyChangedEventArgs e) => EstablishConnection();

   internal override void Retry()
   {
      CloseConnection();
      EstablishConnection();
   }

   internal void Forget()
   {
      CloseConnection();
      ForgetResolution();
   }

   private void ReleaseSource()
   {
      BindingUpdateQueue.Remove(this);   // F2: a closed binding must not be applied by a later flush
      _reconnectPending = false;
      if (_observed != null)
      {
         SharedSourceRegistry.Unsubscribe(_observed, this);   // O(1) remove - the reason a shrunk window can release cheaply
         _observed = null;
      }
      if (_observedItems != null)
      {
         SharedSourceRegistry.UnsubscribeItems(_observedItems, this);
         _observedItems = null;
      }
      if (_observedComponent != null)
      {
         _observedComponent.PropertyChanged -= OnSourceComponentChanged;
         _observedComponent = null;
      }
      if ((Mode == BindingMode.TwoWay || Mode == BindingMode.OneWayToSource) && !IsProducer && Target != null)
         Target.PropertyChanged -= OnTargetPropertyChanged;
      UnwatchFocus();
      _sourceBehind = false;
   }

   private void WatchPassed()
   {
      if (_passed == null)
      {
         return;
      }

      foreach (var (owner, segment) in _passed)
      {
         if (owner is AdamantiumComponent component)
         {
            component.PropertyChanged += OnPassedComponentChanged;
         }

         if (owner is INotifyPropertyChanged notifying && !ReferenceEquals(owner, _observed))
         {
            SharedSourceRegistry.Subscribe(notifying, this);
         }

         if (owner is INotifyCollectionChanged items && PathSegments.IsIndex(segment) && !ReferenceEquals(owner, _observedItems))
         {
            SharedSourceRegistry.SubscribeItems(items, this);
         }
      }
   }

   private void UnwatchPassed()
   {
      if (_passed == null)
      {
         return;
      }

      foreach (var (owner, segment) in _passed)
      {
         if (owner is AdamantiumComponent component)
         {
            component.PropertyChanged -= OnPassedComponentChanged;
         }

         if (owner is INotifyPropertyChanged notifying && !ReferenceEquals(owner, _observed))
         {
            SharedSourceRegistry.Unsubscribe(notifying, this);
         }

         if (owner is INotifyCollectionChanged items && PathSegments.IsIndex(segment) && !ReferenceEquals(owner, _observedItems))
         {
            SharedSourceRegistry.UnsubscribeItems(items, this);
         }
      }
   }

   // Called by SharedSourceRegistry: the items of a collection on the path changed, the same as the collection saying
   // "Item[]" itself. Any change, as in WPF: whether it reaches the index depends on what kind of index it is - a
   // position moves with an insert before it, a dictionary's key does not - and the binding cannot tell which.
   // On any thread through the same door as a source's own change, with its guards against the echo of our own write.
   internal void OnItemsChanged(object sender, NotifyCollectionChangedEventArgs e) => OnSourcePropertyChanged(sender, ItemsChangedArgs);

   private void OnPassedComponentChanged(object sender, AdamantiumPropertyChangedEventArgs e)
   {
      if (_writingSource || !Passes(sender, e.Property?.Name))
      {
         return;
      }

      _reconnectPending = true;
      ScheduleUpdate();
   }

   private bool Passes(object sender, string propertyName)
   {
      if (_passed == null)
      {
         return false;
      }

      foreach (var (owner, segment) in _passed)
      {
         if (ReferenceEquals(owner, sender) && PathSegments.IsChangedBy(segment, propertyName))
         {
            return true;
         }
      }

      return false;
   }

   private void ForgetResolution()
   {
      ResolvedSource = null;
      _source = null;
      SourcePropertyName = null;
      _bindToSource = false;
      _leaf = null;
      _passed?.Clear();
      if (_boxes != null)
      {
         Array.Clear(_boxes);
      }
   }

   // Source = explicit Binding.Source, else the target's DataContext. Walk all but the last path segment to reach
   // the object that owns the bound property; the leaf segment is the property we read/observe.
   private void ResolveSource()
   {
      ForgetResolution();
      StopAwaitingAttach();
      Status = BindingStatus.Active;

      var named = Binding.Source == null && !string.IsNullOrEmpty(Binding.ElementName);
      var root = Binding.Source ?? (named ? ResolveElementName() : ContextRoot());
      var path = Binding.Path?.Path;
      if (root == null)
      {
         if (named && AnchorElement(Target) is { } anchor)
         {
            if (anchor.IsAttachedToVisualTree)
            {
               Fail($"{Place}: no element named '{Binding.ElementName}' in the tree.");
            }
            else
            {
               AwaitAttach(anchor);
            }
         }
         // Reading the context the element inherits before the element stands anywhere: read again once it does.
         else if (!named && Binding.Source == null && _contextOwner == null && ReadsInheritedContext
                  && AnchorElement(Target) is { IsAttachedToVisualTree: false } waiting)
         {
            AwaitAttach(waiting);
         }

         return;
      }

      // Empty path with a source -> bind to the SOURCE OBJECT ITSELF ({Binding}, {Binding ElementName=x}, {Binding Source=y}),
      // the standard WPF behavior. There is no leaf property to read/observe - the value simply IS the resolved source.
      if (string.IsNullOrEmpty(path))
      {
         ResolvedSource = root;
         _bindToSource = true;
         return;
      }

      // Split ONCE per expression, not per resolve: the path is fixed for the binding's life, but ResolveSource runs on
      // every DataContext change (every rebind of every recycled tile) - a fresh string[] alloc per call was steady GC
      // churn on the scroll hot path.
      var segments = _segments ??= PathSegments.Split(path);
      object current = root;
      for (var i = 0; i < segments.Length - 1 && current != null; i++)
      {
         if (current is INotifyPropertyChanged or AdamantiumComponent
             || (current is INotifyCollectionChanged && PathSegments.IsIndex(segments[i])))
         {
            (_passed ??= []).Add((current, segments[i]));
         }

         if (PathSegments.Find(current.GetType(), segments[i]) is not { } accessor)
         {
            ReportMissing(current.GetType(), segments[i]);
            return;
         }

         current = Read(accessor, current);
      }

      if (current == null)
         return;

      if (current.GetType().IsValueType)
      {
         _leaf = PathSegments.Find(current.GetType(), segments[^1]);
         if (_leaf == null)
         {
            ReportMissing(current.GetType(), segments[^1]);
            return;
         }

         _boxes ??= new object[segments.Length];
         ResolvedSource = root;
         SourcePropertyName = segments[0];
         if (_passed is { Count: 1 } && ReferenceEquals(_passed[0].Owner, root))
         {
            _passed.Clear();
         }

         return;
      }

      ResolvedSource = current;
      SourcePropertyName = segments[^1];
      _source = PathSegments.Find(current.GetType(), SourcePropertyName);
      if (_source == null)
      {
         ReportMissing(current.GetType(), SourcePropertyName);
      }
   }

   private void AwaitAttach(IUIComponent anchor)
   {
      _awaitingAttach = anchor;
      anchor.AttachedToVisualTreeEvent += OnAnchorAttached;
   }

   private void StopAwaitingAttach()
   {
      if (_awaitingAttach == null)
      {
         return;
      }

      _awaitingAttach.AttachedToVisualTreeEvent -= OnAnchorAttached;
      _awaitingAttach = null;
   }

   private void OnAnchorAttached(object sender, VisualTreeAttachmentEventArgs e)
   {
      StopAwaitingAttach();
      _reconnectPending = true;
      ScheduleUpdate();
   }

   private void ReportMissing(Type owner, string member)
   {
      Fail($"{Place}: path '{Binding.Path?.Path}' breaks at '{member}' - {owner.Name} has no such property.");
   }

   // {Binding Path, ElementName=X}: the source is the element named X in the target's tree (not the DataContext). Resolved
   // by walking to the tree root and searching for a matching Name - re-runs with ResolveSource on every DataContext change
   // (attach), so a forward-referenced element resolves once the whole tree exists. Null until then.
   private object ResolveElementName()
   {
      if (string.IsNullOrEmpty(Binding.ElementName)) return null;

      // A NON-VISUAL target - a brush, a pen, a gradient stop - has no place in the tree to search FROM, so it borrows
      // the element that holds it (the same InheritanceParent a resource lookup uses; see Brush.Anchor). Without this
      // an ElementName written on a brush resolved to nothing, silently - and a VisualBrush cannot name its source at
      // all in markup, which is the only way to write one.
      var target = AnchorElement(Target);
      if (target == null) 
         return null;

      // The TEMPLATE first, when this binding was written inside one. A template is its own namescope - its names belong
      // to the control that applied it, not to the window - so they are not on the visual tree under Name and the walk
      // below cannot see them. Without this an ElementName inside a ControlTemplate silently resolved to nothing, which
      // is a binding that never reports a problem and simply never has a value.
      if (target.TemplatedParent is ITemplateHost host && host.GetTemplateChild(Binding.ElementName) is IUIComponent inTemplate)
         return inTemplate;

      for (IFundamentalUIComponent node = target; node != null; node = (node as IUIComponent)?.VisualParent ?? node.LogicalParent)
      {
         if (NameScope.Find(node, Binding.ElementName) is { } declared)
         {
            return declared;
         }
      }

      var root = target;
      while (root.VisualParent is { } parent) root = parent;
      return FindByName(root, Binding.ElementName, []);
   }

   // The element a search starts from: the target itself when it is one, otherwise the nearest one holding it.
   private static IUIComponent AnchorElement(object target)
   {
      for (var node = target as IAdamantiumComponent; node != null; node = node.InheritanceParent)
      {
         if (node is IUIComponent element) return element;
      }

      return null;
   }

   private static IFundamentalUIComponent FindByName(IFundamentalUIComponent node, string name,
      HashSet<IFundamentalUIComponent> searched)
   {
      if (!searched.Add(node))
      {
         return null;
      }

      if (node.Name == name)
      {
         return node;
      }

      if (node is IUIComponent visual)
      {
         foreach (var child in visual.VisualChildren)
         {
            if (FindByName(child, name, searched) is { } found)
            {
               return found;
            }
         }
      }

      foreach (var child in node.LogicalChildren)
      {
         if (FindByName(child, name, searched) is { } found)
         {
            return found;
         }
      }

      return null;
   }

   // True while UpdateSource writes the source, so this expression does not echo its own write back a frame later.
   private bool _writingSource;

   // THE SOURCE SPOKE WHILE WE WERE WRITING IT. Not the echo of our own value - that one is thrown away - but the fact
   // that it said anything at all, which is the difference between a source that ANSWERED the write with another value
   // and one that simply ignored it. See UpdateSource.
   private bool _sourceSpoke;

   // Called by SharedSourceRegistry (the source's single fan-out handler), not subscribed directly.
   internal void OnSourcePropertyChanged(object sender, PropertyChangedEventArgs e)
   {
      // Said by the object the value is read off: a collection further up a path of indexes (Rows[0][1]) says "Item[]"
      // too, and that one moves the path, not the value.
      var ours = ReferenceEquals(sender, ResolvedSource) && PathSegments.IsChangedBy(SourcePropertyName, e.PropertyName);

      if (_writingSource)   // our own TwoWay write-back - don't echo it back to the target
      {
         if (ours) _sourceSpoke = true;
         return;
      }

      // Our own write run on the source's thread, which looks at what the source took itself; or a value of ours still on
      // its way there, which will overwrite this one - showing it meanwhile would throw the field back while it is dragged.
      if (ours && (_writingOnSourceThread || _sourceWriteHanded))
      {
         return;
      }

      // Told on the source's own thread: the path is the UI's thread's to walk, so the flush works out what changed.
      if (!OnUiThread)
      {
         TellChangedElsewhere();
         return;
      }

      if (Passes(sender, e.PropertyName))
      {
         _reconnectPending = true;
         ScheduleUpdate();
         return;
      }

      // F2: a runtime source change is batched + coalesced (applied once per frame), not pushed synchronously.
      if (ours)
      {
         if (_delayed)
         {
            DropWhatWaits();
         }

         MarkSourceAhead();
      }
   }

   private void MarkSourceAhead()
   {
      _sourceAhead = true;
      ScheduleUpdate();
   }

   private void TellChangedElsewhere()
   {
      // Let go of its source on the UI's thread meanwhile: a closed binding is not queued again.
      if (_observed == null && _observedItems == null)
         return;

      _changedElsewhere = true;
      ValuePending = true;
      BindingUpdateQueue.Enqueue(this);
   }

   // A source on another thread moves on its own all the time - a game world's, each frame - and an edit typed meanwhile
   // is the user's to make, not one decided against an old value: it goes to the source's thread, after what moved it.
   private bool IsSourceAheadOfTarget() =>
      _sourceAhead && Mode == BindingMode.TwoWay && !_bindToSource && (_leaf != null || _source != null)
      && SourceThread() == null && !Equals(ReadSource(), _syncedSource);

   // The thread this binding writes its source on, when it works there; null when it writes it at once.
   private ISourceThread SourceThread() =>
      Binding.WorkOnSourceThread && SourceSlot().Property == null && BindingEngine.GetSourceThread(Target) is { } thread
      && thread.Holds(ObjectWritten(out _))
         ? thread
         : null;

   // The object a write changes, and its property: the source itself, or - for a path ending inside a struct - the last
   // object on the way that is not a copy, which the struct is put back into. A camera's view model passes the camera on
   // to its OrthoScale.
   private object ObjectWritten(out string property)
   {
      property = SourcePropertyName;
      if (_leaf == null || !Walk())
         return ResolvedSource;

      for (var i = _boxes.Length - 1; i >= 0; i--)
      {
         if (_boxes[i] != null && !_boxes[i].GetType().IsValueType)
         {
            property = _segments[i];
            return _boxes[i];
         }
      }

      return ResolvedSource;
   }

   // Element source ({ElementName}) property changed via the AdamantiumProperty system - push to the target if it's the
   // property we bind.
   private void OnSourceComponentChanged(object sender, AdamantiumPropertyChangedEventArgs e)
   {
      var ours = e.Property?.Name == SourcePropertyName;

      if (_writingSource)   // our own TwoWay write-back - don't echo it back to the target
      {
         if (ours) _sourceSpoke = true;
         return;
      }

      if (ours)
      {
         MarkSourceAhead();
      }
   }

   // F2: the coalesced apply reads the current source value (producer mode publishes ProducedValue, top-level pushes
   // to the target) - same path as a source change, just deferred to the per-frame flush.
   internal override void ApplyPending()
   {
      var errorsOnly = _errorsPending && !ValuePending;
      _errorsPending = false;
      ValuePending = false;
      if (_changedElsewhere)
      {
         // A change told on the source's thread: one of the objects the path passes may have been replaced - walked
         // again - or only the value moved.
         _changedElsewhere = false;
         if (_passed is { Count: > 0 })
            _reconnectPending = true;
         else
            _sourceAhead = true;
      }

      if (!_reconnectPending)
      {
         if (!errorsOnly) Refresh();
         if (_errorSource != null) ShowErrors();
         return;
      }

      _reconnectPending = false;
      CloseConnection();
      EstablishConnection();
   }

   // A trigger's value shown over a binding below it - a template's, at Template - is the trigger's, not an edit of the
   // target: written back, it would change the source and stay in the binding's slot once the trigger let go. A
   // trigger's own binding is the trigger's value.
   private bool ShownByATrigger() =>
      TriggerToken == null && Priority > ValuePriority.Trigger && Target is AdamantiumComponent component &&
      component.GetValueSource(TargetProperty) == ValuePriority.Trigger;

   private void OnTargetPropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
   {
      if (_writingTarget)
      {
         _targetMoved |= e.Property == TargetProperty;
         return;
      }

      if (Mode is not (BindingMode.TwoWay or BindingMode.OneWayToSource) || e.Property != TargetProperty) return;
      if (ShownByATrigger())
      {
         return;
      }

      if (IsSourceAheadOfTarget())
      {
         return;
      }

      switch (Trigger)
      {
         case UpdateSourceTrigger.Explicit:
            break;
         case UpdateSourceTrigger.LostFocus when Target is IInputComponent input && HoldsFocus(input):
            _sourceBehind = true;
            break;
         case UpdateSourceTrigger.PropertyChanged when Binding.Delay > 0:
            WriteAfterTheDelay();
            break;
         default:
            UpdateSource();
            break;
      }
   }

   // The delay's timer, made at the first change that waits, and whether the source waits on it.
   private DispatcherTimer _delay;
   private bool _delayed;

   // Each change starts the wait again: the source is written once the changes stop.
   private void WriteAfterTheDelay()
   {
      _sourceBehind = true;
      _delayed = true;
      if (_delay == null)
      {
         _delay = new DispatcherTimer();
         _delay.Tick += OnDelayed;
      }

      // One tick, the delay after the last change: the interval as long, and the tick stops it.
      var wait = TimeSpan.FromMilliseconds(Binding.Delay);
      _delay.Interval = wait;
      _delay.Start(wait);
   }

   private void OnDelayed(object sender, EventArgs e)
   {
      _delay?.Stop();
      if (_delayed && _sourceBehind)
      {
         UpdateSource();
      }
   }

   // The change waiting - out its delay, or for the keyboard to leave - written to the source still held: the one it was
   // made for.
   private void WriteWhatWaits()
   {
      if (_sourceBehind && ResolvedSource != null)
      {
         UpdateSource();
      }
   }

   // The source moved while a change waited: the target shows what the source holds now, and the change waiting was made
   // against what it held before.
   private void DropWhatWaits()
   {
      _sourceBehind = false;
      _delayed = false;
      _delay?.Stop();
   }

   private void StopDelay()
   {
      _delayed = false;
      if (_delay != null)
      {
         _delay.Tick -= OnDelayed;
         _delay.Dispose();
         _delay = null;
      }
   }

   // The binding's own trigger, else the target property's default for the target's type; PropertyChanged when neither
   // says.
   private UpdateSourceTrigger Trigger
   {
      get
      {
         var trigger = Binding.UpdateSourceTrigger;
         if (trigger == UpdateSourceTrigger.Default && TargetProperty != null && Target != null)
         {
            trigger = TargetProperty.GetDefaultMetadata(Target.GetType())?.DefaultUpdateSourceTrigger ?? UpdateSourceTrigger.Default;
         }

         return trigger == UpdateSourceTrigger.Default ? UpdateSourceTrigger.PropertyChanged : trigger;
      }
   }

   private bool _sourceBehind;
   private IInputComponent _focusWatched;

   private void WatchFocus()
   {
      // A change waiting out its delay is written, too, when the keyboard leaves: what was typed is the source's then.
      var watched = Mode is BindingMode.TwoWay or BindingMode.OneWayToSource && !IsProducer &&
                    (Trigger == UpdateSourceTrigger.LostFocus || Trigger == UpdateSourceTrigger.PropertyChanged && Binding.Delay > 0)
         ? Target as IInputComponent
         : null;
      if (ReferenceEquals(watched, _focusWatched)) return;

      if (_focusWatched != null) _focusWatched.LostFocus -= OnTargetLostFocus;
      _focusWatched = watched;
      if (_focusWatched != null) _focusWatched.LostFocus += OnTargetLostFocus;
   }

   private void UnwatchFocus()
   {
      if (_focusWatched != null) _focusWatched.LostFocus -= OnTargetLostFocus;
      _focusWatched = null;
   }

   private void OnTargetLostFocus(object sender, RoutedEventArgs e)
   {
      if (_sourceBehind && !HoldsFocus((IInputComponent)sender)) UpdateSource();
   }

   private static bool HoldsFocus(IInputComponent target)
   {
      for (var node = Input.FocusManager.Focused as IUIComponent; node != null; node = node.VisualParent)
      {
         if (ReferenceEquals(node, target)) return true;
      }

      return false;
   }

   // Top-level: push to the target property. Producer: publish ProducedValue for a parent MultiBinding.
   private void Refresh()
   {
      if (IsProducer)
      {
         // A producer feeds a trigger's condition or a MultiBinding's converter, and both of those compare against
         // NULL, not against the engine's unset token. The distinction is the target property's business, and a
         // producer has none.
         var produced = ComputeValue(typeof(object));
         if (ProducesText)
         {
            produced = Formatted(produced, typeof(string));
         }

         ProducedValue = ReferenceEquals(produced, AdamantiumProperty.UnsetValue) ? null : produced;
         RaiseValueChanged();
      }
      else
      {
         UpdateTarget();
      }
   }

   // Reads the source through the converter, applying FallbackValue/TargetNullValue. Returns UNSET, not null, when
   // nothing resolved; a resolved null is a value.
   private object ComputeValue(Type targetType) => Formatted(ReadValue(targetType), targetType);

   // StringFormat lived on every binding, traveled into every expression, and was read by NOBODY except MultiBinding:
   // a single binding took the format, ignored it and showed the raw value without a word. Only where it can mean
   // something - a string target, a value that exists. A PRODUCER (trigger condition, MultiBinding input) asks for
   // object and must keep its type: a comparison against a formatted string is not the comparison that was written.
   private object Formatted(object value, Type targetType)
   {
      if (targetType != typeof(string) || string.IsNullOrEmpty(BindingBase.StringFormat)) return value;
      if (value == null || ReferenceEquals(value, AdamantiumProperty.UnsetValue)) return value;

      return string.Format(FormatCulture, BindingBase.StringFormat, value);
   }

   private object ReadValue(Type targetType)
   {
      NoteReadBeforeWrite();

      // Empty-path binding: the value is the resolved source object itself (optionally run through the converter).
      if (_bindToSource)
      {
         if (ResolvedSource == null)
            return InPlaceOfNull() ?? AdamantiumProperty.UnsetValue;

         return Binding.Converter != null ? ConvertCached(ResolvedSource, targetType) : ResolvedSource;
      }
      if (_leaf != null)
      {
         if (!Walk()) return Fallback() ?? AdamantiumProperty.UnsetValue;

         var read = Read(_leaf, _boxes[^1]);
         _lastRead = read;
         if (Binding.Converter != null) read = ConvertCached(read, targetType);
         return read ?? InPlaceOfNull();
      }
      if (_source == null)
      {
         return Fallback() ?? AdamantiumProperty.UnsetValue;
      }

      var value = Read(_source, ResolvedSource);
      _lastRead = value;
      if (Binding.Converter != null)
         value = ConvertCached(value, targetType);
      if (value == null)
         value = InPlaceOfNull();
      return value;
   }

   private object Fallback() => Substitute(BindingBase.FallbackValue);

   private object InPlaceOfNull() => Substitute(BindingBase.TargetNullValue ?? BindingBase.FallbackValue);

   // Converted-value cache weakly keyed by source object: one instance per item across rebinds, re-converted when the
   // raw input or the converter changes. Value-type sources convert directly. ONE entry per slot, the converter kept in
   // it rather than in the key: a converter made per element handed every realized element a new key, and each source
   // kept every brush ever converted for it - thousands a visit.
   private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<object,
      Dictionary<(Type, string, object, CultureInfo), (IValueConverter Converter, object Raw, object Converted)>> _convertCache = new();

   private object ConvertCached(object raw, Type targetType)
   {
      var culture = FormatCulture;
      var source = ResolvedSource;
      var converter = Binding.Converter;
      var parameter = Binding.ConverterParameter;
      if (source == null || source.GetType().IsValueType)
         return converter.Convert(raw, targetType, parameter, culture);

      var cache = _convertCache.GetOrCreateValue(source);
      var key = (targetType, SourcePropertyName, parameter, culture);
      if (cache.TryGetValue(key, out var entry) && ReferenceEquals(entry.Converter, converter) && Equals(entry.Raw, raw))
         return entry.Converted;

      var converted = converter.Convert(raw, targetType, parameter, culture);
      cache[key] = (converter, raw, converted);
      return converted;
   }

   public override void UpdateTarget()
   {
      _sourceAhead = false;
      if (TargetProperty == null) return;
      _lastRead = null;
      var value = ComputeValue(TargetProperty.PropertyType);
      _syncedSource = _lastRead;
      // Nothing to say - no source, no path, no fallback: leave the target where it is. A resolved null is NOT that; it
      // is the source asking for the property's default back, and refusing to carry it meant no page could ever hand
      // one of the "null = let the theme decide" properties back to the theme from markup.
      if (ReferenceEquals(value, AdamantiumProperty.UnsetValue)) return;
      // ...and a property with no way to HOLD nothing cannot be handed one either. A double has no null to go back to,
      // and the slot would be read as (double)null - the mirror of the rule UpdateSource already applies on the way out.
      if (value == null && !CanHoldNothing(TargetProperty.PropertyType)) return;
      // Can't make the value fit the target type (e.g. a FallbackValue="50" on an ICommand property)? Leave the target
      // at its default instead of pushing an incompatible value, which would throw in SetValue and abort the whole load.
      if (!TryCoerce(value, TargetProperty.PropertyType, out var coerced, FormatCulture)) return;

      // Text a target of any content holds - a header, a button's content - is words as a text target's are.
      if (!_saysText && coerced is string && Mode != BindingMode.TwoWay && TargetProperty.PropertyType == typeof(object))
      {
         _saysText = true;
         LanguageFollowers.Follow(this);
      }

      var outerWriting = _writingTarget;
      var outerMoved = _targetMoved;
      bool moved;

      _targetMoved = false;
      _writingTarget = true;
      try
      {
         WriteTarget(coerced);
      }
      finally
      {
         moved = _targetMoved;
         _writingTarget = outerWriting;
         _targetMoved = outerMoved;
      }

      if (moved && Mode == BindingMode.TwoWay && !Equals(Target.GetValue(TargetProperty), coerced))
      {
         UpdateSource();
      }

      RuntimeStats.BindingUpdatesApplied++;   // diagnostics: a binding wrote its target (initial/establish, DataContext re-resolve, or a batched source change)
   }

   private bool Walk() => Walk(ResolvedSource, _segments, _boxes);

   // Walks the path from the root, remembering what each segment was read FROM - the last of them owns the leaf.
   private static bool Walk(object root, string[] segments, object[] boxes)
   {
      var current = root;

      for (var i = 0; i < segments.Length; i++)
      {
         if (current == null) return false;

         boxes[i] = current;
         if (i < segments.Length - 1)
         {
            current = PathSegments.GetValue(current, segments[i]);
         }
      }

      return true;
   }

   private void Backfill(object written) => Backfill(_leaf, _segments, _boxes, written);

   // The leaf into its box, then each box into whatever held it - until something that is not a copy is reached.
   private static void Backfill(PropertyAccessor leaf, string[] segments, object[] boxes, object written)
   {
      leaf.SetValue(boxes[^1], written);

      for (var i = segments.Length - 1; i >= 1; i--)
      {
         if (!boxes[i].GetType().IsValueType)
            return;

         var into = PathSegments.Find(boxes[i - 1].GetType(), segments[i - 1]);
         if (into is not { CanWrite: true })
            return;

         if (boxes[i - 1] is AdamantiumComponent component && component.GetProperty(segments[i - 1]) is { } property)
         {
            if (property.ReadOnly)
               return;
            component.SetCurrentValue(property, boxes[i]);
         }
         else
         {
            into.SetValue(boxes[i - 1], boxes[i]);
         }
      }
   }

   // Hands what is written back to the source's thread: the latest value waits there, and one update at a time is handed
   // over - a number dragged across a frame writes the source once, with where it ended.
   private void HandOver(ISourceThread thread, object written)
   {
      PendingSourceWrite displaced = null;
      bool handed;
      lock (_sourceWriteGate)
      {
         if (_sourceWrite != null && ReferenceEquals(_sourceWrite.Root, ResolvedSource))
         {
            _sourceWrite.Value = written;
         }
         else
         {
            displaced = _sourceWrite;
            _sourceWrite = new PendingSourceWrite(ResolvedSource, _source, _leaf, _segments, written);
         }

         handed = _sourceWriteHanded;
         _sourceWriteHanded = true;
      }

      // A value still waiting for the object the binding pointed at before goes there on its own.
      if (displaced != null)
         thread.Run(() => Write(displaced));

      if (!handed)
         thread.Run(_writeOnSourceThread ??= WriteOnSourceThread);
   }

   private void WriteOnSourceThread()
   {
      PendingSourceWrite write;
      lock (_sourceWriteGate)
      {
         write = _sourceWrite;
         _sourceWrite = null;
         _sourceWriteHanded = false;
      }

      if (write != null)
         Write(write);
   }

   // On the source's thread: the value goes in, through the binding as it stood when the value was written. A source that
   // took something else - clamped it, refused it, or failed to - is shown again by the flush, on the UI's thread, while
   // the binding still points at it; one it no longer points at, or let go of, is left alone. So is one read meanwhile on
   // the UI's thread - an inspector re-reading the line it wrote - which showed it as it was before the write.
   private void Write(PendingSourceWrite write)
   {
      if (write.Root == null)
         return;

      bool took;
      _writingOnSourceThread = true;
      try
      {
         took = Wrote(write);
      }
      catch (Exception e)
      {
         WriteBackFailed(e);
         took = false;
      }
      finally
      {
         _writingOnSourceThread = false;
      }

      var readBefore = _readBeforeWrite;
      _readBeforeWrite = false;

      // Still listening to the object written: a binding closed, or pointed elsewhere, has let go of it.
      if ((!took || readBefore) && (ReferenceEquals(_observed, write.Root) || ReferenceEquals(_observedItems, write.Root)))
         TellChangedElsewhere();
   }

   private bool Wrote(PendingSourceWrite write)
   {
      if (write.Leaf == null)
      {
         write.Source.SetValue(write.Root, write.Value);
         return Equals(Read(write.Source, write.Root), write.Value);
      }

      // Walked on the source's thread only, and one update after another there: the boxes are never shared.
      var boxes = _sourceBoxes ??= new object[write.Segments.Length];
      if (!Walk(write.Root, write.Segments, boxes))
         return false;

      Backfill(write.Leaf, write.Segments, boxes, write.Value);
      return Walk(write.Root, write.Segments, boxes) && Equals(Read(write.Leaf, boxes[^1]), write.Value);
   }

   private object ReadSource()
   {
      NoteReadBeforeWrite();

      if (_leaf == null)
      {
         return Read(_source, ResolvedSource);
      }


      return Walk() ? Read(_leaf, _boxes[^1]) : null;
   }

   private static object Read(PropertyAccessor accessor, object from) => accessor.CanRead ? accessor.GetValue(from) : null;

   // A read on the UI's thread while a write of ours waits for the source's thread sees the source from before it.
   private void NoteReadBeforeWrite()
   {
      if ((_sourceWriteHanded || _writingOnSourceThread) && OnUiThread)
         _readBeforeWrite = true;
   }

   private void WriteSource(object written)
   {
      if (_leaf != null)
      {
         Backfill(written);
         return;
      }

      var (component, property) = SourceSlot();
      if (property != null)
      {
         // A read-only property is the control's to set, as in WPF, which refuses to write one back.
         if (!property.ReadOnly) component.SetCurrentValue(property, written);
         return;
      }

      _source.SetValue(ResolvedSource, written);
   }

   // Logged, not thrown, as WPF does: the write runs inside the target's change notification, and an exception there
   // silenced every listener after this binding - a theme trigger included.
   private void WriteBackFailed(Exception e)
   {
      var cause = e.GetBaseException();
      BindingTrace.Log(
         $"Writing {TargetProperty?.Name} back to '{SourcePropertyName}' failed: {cause.GetType().Name}: {cause.Message}");
   }

   public override void UpdateSource()
   {
      _sourceBehind = false;
      _delayed = false;
      _delay?.Stop();
      var sourceType = _leaf?.ValueType ?? _source?.ValueType;
      if (sourceType == null || !IsSourceWritable || TargetProperty == null) return;
      if (_leaf != null && !Walk()) return;

      var targetValue = Target.GetValue(TargetProperty);
      var value = targetValue;
      if (Binding.Converter != null)
      {
         try
         {
            value = Binding.Converter.ConvertBack(value, sourceType, Binding.ConverterParameter, FormatCulture);
         }
         catch (Exception e)
         {
            WriteBackFailed(e);
            return;
         }
      }

      if (ReferenceEquals(value, AdamantiumProperty.UnsetValue))
      {
         return;
      }

      // "No value" cannot be written into a source that has no way to hold it: a NumericUpDown that was cleared has a
      // null Value, and a view-model exposing a plain double would take it as a reflection error mid-keystroke. Leave
      // the source at what it last agreed to instead - and leave our own copy of it alone too, since nothing moved.
      if (value == null && sourceType.IsValueType && Nullable.GetUnderlyingType(sourceType) == null)
      {
         return;
      }

      // Guard the ECHO (see _writingSource): our synchronous source write must not schedule a source->target push back.
      var written = TryCoerce(value, sourceType, out var fitted, FormatCulture) ? fitted : value;

      // A source on another thread is written there; the target keeps what was typed, and what the source took comes
      // back as any change of it does.
      if (SourceThread() is { } thread)
      {
         HandOver(thread, written);
         _syncedSource = written;
         if (Mode == BindingMode.TwoWay && !_syncingSlot)
         {
            _syncingSlot = true;
            try
            {
               WriteTarget(targetValue);
            }
            finally
            {
               _syncingSlot = false;
            }
         }

         return;
      }

      _sourceSpoke = false;
      _writingSource = true;
      try
      {
         WriteSource(written);
         _syncedSource = written;
      }
      catch (Exception e)
      {
         WriteBackFailed(e);
         return;
      }
      finally
      {
         _writingSource = false;
      }

      // Sync the Binding slot to what was written, since the echo guard skips that refresh; otherwise a later
      // re-coercion resurrects a pre-clamp value.
      if (Mode != BindingMode.TwoWay || _syncingSlot)
         return;

      _syncingSlot = true;
      try
      {
         // If the source raised a change and holds something else (clamped, or reset), take its answer; a source that
         // silently ignored the write is not re-read.
         if (_sourceSpoke && !Equals(ReadSource(), written))
         {
            UpdateTarget();
         }
         else
         {
            WriteTarget(targetValue);
         }
      }
      finally
      {
         _syncingSlot = false;
      }
   }

   private bool _syncingSlot;   // see UpdateSource: the slot refresh must not drive another write-back

}
