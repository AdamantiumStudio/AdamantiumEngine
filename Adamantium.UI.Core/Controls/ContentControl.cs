using Adamantium.UI.Controls.Base;
using Adamantium.UI.Controls.Automation;
using Adamantium.UI.Controls.Text;
using Adamantium.UI.Core;
using Adamantium.UI.Core.Automation;
using Adamantium.UI.Core.Graphics;
using Adamantium.UI.Core.RoutedEvents;
using Adamantium.UI.Core.Templates;

namespace Adamantium.UI.Controls;

public class ContentControl : Control, IContentControl
{
   private IUIComponent _currentVisualChild;
   private IUIComponent _outgoingVisualChild;
   private bool _transitionPending;

   private ContentPresenter _contentPresenter;
   private bool _contentChanged;

   public static readonly AdamantiumProperty ContentProperty = AdamantiumProperty.Register(nameof(Content),
      typeof(object), typeof(ContentControl), new PropertyMetadata(null, PropertyMetadataOptions.AffectsMeasure, ContentChangedCallback));
   
   public static readonly AdamantiumProperty HorizontalContentAlignmentProperty = AdamantiumProperty.Register(nameof(HorizontalContentAlignment),
      typeof(HorizontalAlignment), typeof(MeasurableUIComponent), new PropertyMetadata(HorizontalAlignment.Stretch, PropertyMetadataOptions.AffectsArrange));

   public static readonly AdamantiumProperty VerticalContentAlignmentProperty = AdamantiumProperty.Register(nameof(VerticalContentAlignment),
      typeof(VerticalAlignment), typeof(MeasurableUIComponent), new PropertyMetadata(VerticalAlignment.Stretch, PropertyMetadataOptions.AffectsArrange));
   
   public static readonly AdamantiumProperty ContentTemplateProperty = AdamantiumProperty.Register(nameof(ContentTemplate),
      typeof(DataTemplate), typeof(ContentControl), new PropertyMetadata(null, OnContentTemplateChanged));
    
   public static readonly AdamantiumProperty ContentTemplateSelectorProperty = AdamantiumProperty.Register(nameof(ContentTemplateSelector),
      typeof(DataTemplateSelector), typeof(ContentControl), new PropertyMetadata(null, OnContentTemplateSelectorChanged));

   public static readonly AdamantiumProperty ContentTransitionProperty = AdamantiumProperty.Register(nameof(ContentTransition),
      typeof(ContentTransition), typeof(ContentControl), new PropertyMetadata(ContentTransition.None));

   public static readonly AdamantiumProperty TransitionDurationProperty = AdamantiumProperty.Register(nameof(TransitionDuration),
      typeof(Double), typeof(ContentControl), new PropertyMetadata(0.25));

   private static void ContentChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
   {
      if (a is ContentControl o)
      {
         if (e.OldValue is UIComponent { ContentOwner: var owner } old && ReferenceEquals(owner, o))
         {
            old.ContentOwner = null;
            // Parked as a tab's page while another was shown: not coming back for this control any more.
            ParkedVisuals.Forget(old);
         }

         if (e.NewValue is UIComponent content && !o.IsGivenByTemplate(ContentProperty))
            content.ContentOwner = o;
         o.ChangeContent(e.OldValue, o.HoldsContent ? e.NewValue : null);
         o.OnContentChangedInternal(e.OldValue, e.NewValue);
      }
   }

   /// <summary>Lets <paramref name="oldContent"/> go and takes <paramref name="newContent"/>. What it lets go another
   /// control still has as its Content - handed it by a binding while this one held it - that control takes.</summary>
   internal void ChangeContent(object oldContent, object newContent)
   {
      ChangeLogicalChild(ContentProperty, oldContent, newContent);

      if (oldContent is UIComponent { LogicalParent: null, ContentOwner: { IsDiscarded: false, HoldsContent: true } next } left
          && !ReferenceEquals(next, this) && ReferenceEquals(next.Content, left))
      {
         next.ChangeContent(null, left);
      }
   }

   /// <summary>Whether this control holds its content now - always, but for one whose content is shown elsewhere
   /// (a tab's page), which holds it while it is shown, so the page's view model is made when it is first opened.</summary>
   internal virtual bool HoldsContent => true;

   /// <summary>Whether what it shows is lent to it by the elements it shows for, one after another - a shared card -
   /// and goes back to them, not away.</summary>
   internal virtual bool ShowsLentContent => false;

   // Lent, not owned: the Content of a control still alive, which takes it along wherever it goes - a host showing it
   // (a tab strip's page, a template's presenter) lets it go without discarding it.
   internal static bool IsLentContent(IUIComponent visual) =>
      visual is UIComponent { ContentOwner: { IsDiscarded: false } owner } && ReferenceEquals(owner.Content, visual);
    
   private static void OnContentTemplateChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
   {
      if (a is ContentControl o)
      {
         o.OnContentChangedInternal(e.OldValue, e.NewValue);
      }
   }
    
   private static void OnContentTemplateSelectorChanged(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
   {
      if (a is ContentControl o)
      {
         o.OnContentChangedInternal(e.OldValue, e.NewValue);
      }
   }
    
   [Content]
   public object Content
   {
      get => GetValue(ContentProperty);
      set => SetValue(ContentProperty, value);
   }
   
   public DataTemplate ContentTemplate
   {
      get => GetValue<DataTemplate>(ContentTemplateProperty);
      set => SetValue(ContentTemplateProperty, value);
   }

   public DataTemplateSelector ContentTemplateSelector
   {
      get => GetValue<DataTemplateSelector>(ContentTemplateSelectorProperty);
      set => SetValue(ContentTemplateSelectorProperty, value);
   }
   
   public VerticalAlignment VerticalContentAlignment
   {
      get => GetValue<VerticalAlignment>(VerticalContentAlignmentProperty);
      set => SetValue(VerticalContentAlignmentProperty, value);
   }

   public HorizontalAlignment HorizontalContentAlignment
   {
      get => GetValue<HorizontalAlignment>(HorizontalContentAlignmentProperty);
      set => SetValue(HorizontalContentAlignmentProperty, value);
   }

   /// <summary>The animation played when <see cref="Content"/> is replaced. Defaults to <see cref="ContentTransition.None"/>.</summary>
   public ContentTransition ContentTransition
   {
      get => GetValue<ContentTransition>(ContentTransitionProperty);
      set => SetValue(ContentTransitionProperty, value);
   }

   /// <summary>Duration of the content transition, in seconds. Defaults to 0.25.</summary>
   public Double TransitionDuration
   {
      get => GetValue<Double>(TransitionDurationProperty);
      set => SetValue(TransitionDurationProperty, value);
   }

   public override void OnApplyTemplate()
   {
      base.OnApplyTemplate();
      _contentPresenter = (ContentPresenter)GetTemplateChild("PART_ContentPresenter");
      _contentChanged = true;
   }

   /// <summary>Parks the content kept between visits (<c>x:KeepAlive</c>) for the next template - a theme swapped -
   /// unless the control is left with no template and shows the content itself.</summary>
   protected override void OnTemplateRemoving()
   {
      base.OnTemplateRemoving();
      if (Template != null || !HostsContentWithoutTemplate)
      {
         ContentHost?.ParkShown();
      }
   }

   /// <summary>The part of its template that shows <see cref="Content"/>: <c>PART_ContentPresenter</c> by default.</summary>
   protected virtual ContentPresenter ContentHost => _contentPresenter;

   /// <summary>The template gone, the control shows its content itself on the next measure.</summary>
   public override void OnRemoveTemplate()
   {
      base.OnRemoveTemplate();
      _contentPresenter = null;
      _contentChanged = true;
      InvalidateMeasure();
   }

   private void OnContentChangedInternal(object oldContent, object newContent)
   {
      _contentChanged = true;
      OnContentChanged(oldContent, newContent);
   }

   protected virtual void OnContentChanged(object oldContent, object newContent)
   {

   }

   /// <summary>Whether this control shows its <see cref="Content"/> itself while it has no template. False where the content
   /// is drawn elsewhere, such as a tab's page.</summary>
   protected virtual bool HostsContentWithoutTemplate => true;
   
   private void UpdateVisualsForContent(object content)
   {
      if (!_contentChanged)
         return;
      // Mark the change consumed up-front so a clean measure does not re-run the detach/re-attach below.
      // A later Content/Template change sets _contentChanged = true again (OnContentChangedInternal / OnApplyTemplate).
      _contentChanged = false;

      // A new swap supersedes one still mid-flight: finish the previous transition instantly first.
      RemoveOutgoing();

      // Templated path: PART_ContentPresenter hosts the content (and runs its own transition). Drop any direct child.
      // ...and the same for a control whose content is NOT its to show (see HostsContentWithoutTemplate): being between
      // templates is not a reason to put it on screen anyway.
      if (Template != null || !HostsContentWithoutTemplate)
      {
         if (_currentVisualChild != null)
         {
            StopShowing(_currentVisualChild);
            _currentVisualChild = null;
         }
         return;
      }

      // Animate a selected transition on new content, the first included; never in the designer, where it captures a blank
      // frame.
      var animate = ContentTransition != ContentTransition.None && content != null
                    && !Design.IsDesignMode;

      if (animate && _currentVisualChild != null)
      {
         _outgoingVisualChild = _currentVisualChild;   // keep the old child to slide it out
      }
      else if (_currentVisualChild != null)
      {
         StopShowing(_currentVisualChild);
      }
      _currentVisualChild = null;

      if (content != null)
      {
         // Parked for a template that never came: shown here, it is waited for no more.
         ParkedVisuals.Release(this, content);
         // Data with a template to show it is shown through it, as a template's presenter would.
         _currentVisualChild = content as IUIComponent
            ?? (ContentTemplate != null || ContentTemplateSelector != null
               ? new ContentPresenter
               {
                  Content = content, ContentTemplate = ContentTemplate, ContentTemplateSelector = ContentTemplateSelector
               }
               : Label(content));
      }

      if (_currentVisualChild != null)
      {
         AddVisualChild(_currentVisualChild);
         if (_currentVisualChild.LogicalParent == null) AddLogicalChild(_currentVisualChild);
         else if (!ReferenceEquals(_currentVisualChild.LogicalParent, this))
            ((FundamentalUIComponent)_currentVisualChild).ShowIn(this);
      }

      _transitionPending = animate && _currentVisualChild != null;
   }

   // Plain content shown without a template: its words, large - nothing where no text block can be made.
   private static ITextBlock Label(object content)
   {
      if (ContentPresenter.MakeLabel?.Invoke() is not { } label)
      {
         return null;
      }

      label.SetValue(FontSizeProperty, 28d);
      label.Say(content.ToString());
      return label;
   }

   private void RemoveOutgoing()
   {
      if (_outgoingVisualChild == null)
         return;
      StopShowing(_outgoingVisualChild);
      _outgoingVisualChild = null;
   }

   private void StopShowing(IUIComponent child)
   {
      RemoveVisualChild(child);
      if (!ReferenceEquals(child, Content) && ReferenceEquals(child.LogicalParent, this)) RemoveLogicalChild(child);
   }

   protected override void OnDiscarded()
   {
      base.OnDiscarded();

      // A view the view model still holds must not hold this control in turn.
      if (Content is UIComponent { ContentOwner: var owner } held && ReferenceEquals(owner, this)) held.ContentOwner = null;
      ChangeContent(Content, null);

      if (Content is UIComponent { RootVisual: null, IsDiscarded: false, IsAwaitingReturn: false } content)
      {
         DiscardedVisuals.PublishSubtree(content);
      }
   }

   protected override Size<double> MeasureOverride(Size<double> availableSize)
   {
      UpdateVisualsForContent(Content);
      
      return base.MeasureOverride(availableSize);
   }

   protected override Size<double> ArrangeOverride(Size<double> finalSize)
   {
      foreach (var visual in VisualChildren)
      {
         var child = (IMeasurableComponent)visual;
            
         // A templated control's root fills the whole control; HorizontalContentAlignment is NOT consumed here - it
         // flows through the template (to the ContentPresenter) to position the actual content. Only the untemplated
         // path (hosting content directly) positions that content by the content alignment.
         var childRect = Template != null
            ? new Rect(finalSize)
            : CalculateChildArrangeRect(finalSize, child.DesiredSize, HorizontalContentAlignment, VerticalContentAlignment);
                
         child.Arrange(childRect);
      }

      if (_transitionPending)
      {
         // Start the slide now that both children are arranged at their final rects (size known here). Sliding content
         // can extend past the control while it moves; clip it (enforcement depends on renderer clip support).
         _transitionPending = false;
         ClipToBounds = true;
         ContentTransitions.Run(ContentTransition, TransitionDuration, finalSize, _currentVisualChild, _outgoingVisualChild, RemoveOutgoing);
      }

      return finalSize;
   }

   /// <summary>Arranges the content at its desired size instead of filling the slot, for controls whose visual cannot grow
   /// (CheckBox, RadioButton), so what is drawn and RenderSize agree.</summary>
   protected Size<double> ArrangeContentSize(Size<double> finalSize)
   {
      foreach (var visual in VisualChildren)
      {
         if (visual is not IMeasurableComponent child) continue;
         var size = new Size<double>(Math.Min(child.DesiredSize.Width, finalSize.Width),
                             Math.Min(child.DesiredSize.Height, finalSize.Height));

         // Width/Height/Min/Max still apply, as measure applied them, but never past the slot.
         size = this.ApplyLayoutConstraints(size);
         size = new Size<double>(Math.Min(size.Width, finalSize.Width), Math.Min(size.Height, finalSize.Height));

         child.Arrange(new Rect(size));
         return size;
      }
      return finalSize;
   }

   protected static Rect CalculateChildArrangeRect(
      Size<double> parentFinalSize,
      Size<double> childDesiredSize,
      HorizontalAlignment horizontalAlignment,
      VerticalAlignment verticalAlignment)
   {
      double x = 0;
      double y = 0;
      double width = childDesiredSize.Width;
      double height = childDesiredSize.Height;
        
      if (horizontalAlignment == HorizontalAlignment.Center)
      {
         x = (parentFinalSize.Width - childDesiredSize.Width) / 2;
      }
      else if (horizontalAlignment == HorizontalAlignment.Right)
      {
         x = parentFinalSize.Width - childDesiredSize.Width;
      }
      else if (horizontalAlignment == HorizontalAlignment.Stretch)
      {
         width = parentFinalSize.Width;
      }

      if (verticalAlignment == VerticalAlignment.Center)
      {
         y = (parentFinalSize.Height - childDesiredSize.Height) / 2;
      }
      else if (verticalAlignment == VerticalAlignment.Bottom)
      {
         y = parentFinalSize.Height - childDesiredSize.Height;
      }
      else if (verticalAlignment == VerticalAlignment.Stretch)
      {
         height = parentFinalSize.Height;
      }

      return new Rect(x, y, width, height);
   }

   void IContainer.AddOrSetChildComponent(object component)
   {
      Content = component;
   }

   void IContainer.RemoveAllChildComponents()
   {
      Content = null;
   }

   IReadOnlyList<object> IContainer.GetChildComponents() =>
      Content != null ? new[] { Content } : System.Array.Empty<object>();

   void IContainer.InsertChildComponent(int index, object component) => Content = component;

   void IContainer.RemoveChildComponentAt(int index) => Content = null;
   
   protected override void OnRender(IDrawingContext context)
   {
      // A templated control's chrome is its template (e.g. a Border draws the rounded background/border). Filling a
      // square Background here too would double-render under the template - the square's corners show through a rounded
      // template Border. Only the untemplated convenience path paints the background directly.
      if (Template != null) return;

      var size = new Size<double>(ActualWidth, ActualHeight);

      context.ForControl(this)
         .DrawRectangle(Background, new Rect(size));
   }

   protected override AutomationPeer OnCreateAutomationPeer() => new ContentControlAutomationPeer(this);
}