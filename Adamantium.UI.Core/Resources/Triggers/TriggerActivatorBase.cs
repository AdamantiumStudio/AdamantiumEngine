using System;
using System.Collections.Generic;
using Adamantium.UI.Core.Data;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Resources.Triggers;

/// <summary>
/// Shared machinery for a live trigger: applies/removes the trigger's setters and fires its Enter/Exit actions as the
/// condition crosses, with correct teardown across a runtime template swap. Subclasses decide only WHAT the condition is
/// (one property, or several) and which host properties to watch, then call <see cref="ApplyState"/>.
/// </summary>
public abstract class TriggerActivatorBase : ITriggerActivator
{
    protected readonly ITriggerExecutionContext Context;
    private readonly TriggerBase _trigger;

    // What each setter currently has applied: the EXACT part it was pushed onto plus how to undo it (clear the trigger
    // value, drop any {ThemeResource}/{TemplateBinding} subscription). Tracking the real target - rather than re-asking
    // FindTarget at teardown - keeps cleanup correct across a runtime template swap, where FindTarget would by then
    // return the NEW part and leave the old one dirty and still subscribed (a leak).
    private readonly Dictionary<ISetter, (IAdamantiumComponent Target, Action Teardown)> _applied = new();
    private bool _conditionMet;
    // Of a style whose selector tests the host's properties: the trigger is in force only while they hold. What its own
    // condition last said is kept, to be applied again as the selector's come to hold or stop.
    private readonly SelectorConditionActivator _selectorConditions;
    private bool _ownConditionMet;

    protected TriggerActivatorBase(ITriggerExecutionContext context, TriggerBase trigger)
    {
        Context = context;
        _trigger = trigger;

        TargetsTemplateParts = ReachesTemplateParts(trigger);
        _selectorConditions = (context as StyleTriggerExecutionContext)?.SelectorConditions;
        _selectorConditions?.Follow(this);
    }

    // Whether the trigger reaches template parts through a setter or an action; such triggers are re-pointed on a
    // template rebuild.
    private static bool ReachesTemplateParts(TriggerBase trigger)
    {
        // A trigger that READS a part reaches the template just as surely as one that writes to it: the part it listens
        // to is discarded by a swap, and an activator still subscribed to the old one hears nothing ever again.
        if (trigger is PropertyTrigger { SourceName.Length: > 0 }) return true;

        if (trigger.Setters != null)
            foreach (var setter in trigger.Setters)
                if (!string.IsNullOrEmpty(setter.TargetName))
                    return true;

        return NamesAPart(trigger.EnterActions) || NamesAPart(trigger.ExitActions);
    }

    private static bool NamesAPart(List<ITriggerAction> actions)
    {
        if (actions == null) return false;
        foreach (var action in actions)
            if (action is ITargetedTriggerAction { TargetName: { Length: > 0 } })
                return true;
        return false;
    }

    // A setter or action that names a part reaches the template; one that names nothing touches the host itself. Fixed for
    // the trigger's lifetime - neither its setters nor its actions change - so it is computed once.
    public bool TargetsTemplateParts { get; }

    public abstract void Activate();

    public abstract void Deactivate();

    /// <summary>Subclasses call this on activation and whenever a watched property changes, passing whether the
    /// condition (ALL conditions, for a MultiTrigger) now holds. Setters apply/remove idempotently for as long as it
    /// holds; Enter/Exit actions fire only on the EDGE - when the condition crosses, not on every change.</summary>
    protected void ApplyState(bool conditionMet)
    {
        _ownConditionMet = conditionMet;
        ApplyInForce();
    }

    /// <summary>Applies what its own condition last said, as far as its style's selector lets it - called again when the
    /// selector's conditions come to hold or stop.</summary>
    internal void ApplyInForce() =>
        ApplyCondition(_ownConditionMet && (_selectorConditions == null || _selectorConditions.Hold));

    private void ApplyCondition(bool conditionMet)
    {
        TriggerProbe.Note(_trigger, Context?.HostComponent, conditionMet, _conditionMet);

        if (_trigger.Setters != null)
        {
            foreach (var setter in _trigger.Setters)
            {
                if (conditionMet) ApplySetter(setter);
                else RemoveSetter(setter);
            }
        }

        if (conditionMet && !_conditionMet) InvokeActions(_trigger.EnterActions);
        else if (!conditionMet && _conditionMet) InvokeActions(_trigger.ExitActions);
        _conditionMet = conditionMet;
    }

    /// <summary>Undo every applied setter and reset the edge state (called on Deactivate).</summary>
    protected void TearDown()
    {
        // Snapshot and clear state BEFORE running teardowns: a teardown clears a trigger value, whose property-changed
        // callback can re-enter this activator (RemoveSetter/ApplySetter) and mutate _applied - iterating it live throws
        // "Collection was modified". This is what broke a runtime theme swap on the first triggered control it hit.
        (IAdamantiumComponent Target, Action Teardown)[] teardowns = [.. _applied.Values];
        var wasConditionMet = _conditionMet;
        _applied.Clear();
        _conditionMet = false;
        _ownConditionMet = false;
        foreach (var applied in teardowns)
            applied.Teardown();

        // Torn down while the condition held, so no exit edge: undo the undoable enter-actions rather than running
        // ExitActions, which may start animations.
        var invoked = _actionTargets;
        _actionTargets = null;
        if (!wasConditionMet) return;
        UndoEnterActions(invoked);
    }

    // Undo whatever the ENTER actions left running, on the parts they were actually invoked against.
    private void UndoEnterActions(Dictionary<ITriggerAction, IAdamantiumComponent> invoked)
    {
        if (_trigger.EnterActions == null) return;

        foreach (var action in _trigger.EnterActions)
            if (action is IUndoableTriggerAction undoable)
                undoable.Undo(Context, invoked != null && invoked.TryGetValue(action, out var t) ? t : null);
    }

    private bool _suspended;

    /// <summary>See <see cref="ITriggerActivator.SuspendActions"/>. The setters and the condition stay exactly as they
    /// are - only what is RUNNING is stopped, so nothing has to be re-evaluated when the host comes back.</summary>
    public void SuspendActions()
    {
        if (_suspended || !_conditionMet) return;

        _suspended = true;
        UndoEnterActions(_actionTargets);   // keep the targets: Resume re-invokes and overwrites them
    }

    /// <summary>See <see cref="ITriggerActivator.ResumeActions"/>.</summary>
    public void ResumeActions()
    {
        if (!_suspended) return;

        _suspended = false;
        if (_conditionMet && _trigger.EnterActions != null) InvokeActions(_trigger.EnterActions);
    }

    // What each invoked action actually acted ON. Resolved at INVOKE time and kept, for the same reason the setters' targets
    // are (see _applied): by teardown the template may have been rebuilt, and re-resolving the name would hand back the NEW
    // part - so the action would be undone on something it never touched, and whatever it left running on the OLD part
    // (a looping animation) would tick on forever.
    private Dictionary<ITriggerAction, IAdamantiumComponent> _actionTargets;

    private void InvokeActions(IEnumerable<ITriggerAction> actions)
    {
        foreach (var action in actions)
        {
            if (action is ITargetedTriggerAction targeted)
            {
                _actionTargets ??= new Dictionary<ITriggerAction, IAdamantiumComponent>();
                _actionTargets[action] = Context.FindTarget(targeted.TargetName);
            }
            action.Invoke(Context);
        }
    }

    // A trigger setter's Value is the same family of markers a style setter resolves (see Setter.Apply): a
    // {ResourceReference} (one-shot palette lookup), a {ThemeResource} (live link to the active theme's accent/focus),
    // or a {TemplateBinding} (live link to a property of the templated control - this is what lets ONE template serve
    // both the base and Accent button). A plain string is parsed.
    private void ApplySetter(ISetter setter)
    {
        // A setter target may be any component (a named Aura); only tree-bound markers below require an element.
        var target = Context.FindTarget(setter.TargetName);
        var component = target as IAdamantiumComponent;
        var element = target as IFundamentalUIComponent;

        // Already applied? Same part -> nothing to do (live markers keep themselves current; static ones don't change).
        // Different part (the template was swapped under us) -> undo the old one before re-targeting the new part.
        if (_applied.TryGetValue(setter, out var existing))
        {
            if (ReferenceEquals(existing.Target, component)) return;
            existing.Teardown();
            _applied.Remove(setter);
        }

        if (component == null) return;
        var prop = component.GetProperty(setter.Property);
        if (prop == null) return;

        // The component's classes are its own collection: the trigger adds its classes to it, and takes them back.
        if (Setter.GivesClasses(prop, setter.Value, component, out var owner))
        {
            var giver = (setter, this);
            _applied[setter] = (component, () => owner.TakeBackClasses(giver));
            owner.GiveClasses(giver, Setter.ClassesOf(setter.Value));
            return;
        }

        // The setter is the stack TOKEN: each contribution is tracked independently, so two triggers on the same part
        // property stack (last applied wins) and removing one restores the other instead of clearing the slot.
        switch (setter.Value)
        {
            case ResourceReference resourceReference:
                // Context.Theme is captured when the trigger is wired up - which for an inline <X.Styles> happens during
                // construction, before the element is themed, so it can be null. Fall back to the current theme (the
                // trigger fires later, once live).
                var theme = Context.Theme ?? UIAppContext.Current?.ThemeManager?.CurrentTheme;
                // Tree-scoped from the target when there IS a tree position, so a Local resource is reachable; by key
                // alone for a non-element target (an Aura, a Shadow), which has nowhere to be scoped from.
                object resource = null;
                var found = theme != null && (element != null
                    ? theme.TryGetResource(element, resourceReference.Name, out resource)
                    : theme.TryGetResource(resourceReference.Name, out resource));
                if (found) component.SetTriggerValue(prop, resource, setter);
                _applied[setter] = (component, () => component.ClearTriggerValue(prop, setter));
                break;

            // A live link to the ACTIVE THEME's accent/focus - on a named part outside the tree too (an Aura), which
            // answers to the element it hangs under.
            case ThemeResource themeResource:
                themeResource.Apply(component, setter.Property, ValuePriority.Trigger, setter);
                _applied[setter] = (component, () => ThemeResource.Remove(component, setter.Property, ValuePriority.Trigger, setter));
                break;

            case ObservableResource observableResource:
                observableResource.Apply(component, setter.Property, ValuePriority.Trigger, setter);
                _applied[setter] = (component, () => ObservableResource.Remove(component, setter.Property, ValuePriority.Trigger, setter));
                break;

            case TemplateBinding templateBinding when element != null:
                ApplyTemplateBinding(setter, element, prop, templateBinding);
                break;

            case BindingBase binding:
                Connect(setter, component, prop, ((BindingBase)binding.Clone()).CreateExpression(component, prop));
                break;

            case PerTargetValue perTarget:
                component.SetTriggerValue(prop, perTarget.Create(), setter);
                _applied[setter] = (component, () => component.ClearTriggerValue(prop, setter));
                break;

            default:
                component.SetTriggerValue(prop, TypeCastFactory.CastFromString(setter.Value, prop.PropertyType), setter);
                _applied[setter] = (component, () => component.ClearTriggerValue(prop, setter));
                break;
        }
    }

    private void Connect(ISetter setter, IAdamantiumComponent component, AdamantiumProperty property,
        BindingExpressionBase expression)
    {
        expression.TriggerToken = setter;
        BindingEngine.RegisterOwned(expression, setter);
        _applied[setter] = (component, () =>
        {
            BindingEngine.ClearOwned(component, property, setter);
            component.ClearTriggerValue(property, setter);
        });
    }

    // {TemplateBinding Path} inside a trigger reads Path from the templated control (the host) and pushes it onto the
    // part at Trigger priority, then tracks the host so a later change (e.g. a runtime accent swap) flows through live.
    private void ApplyTemplateBinding(ISetter setter, IFundamentalUIComponent component, AdamantiumProperty targetProperty, TemplateBinding templateBinding)
    {
        var host = Context.HostComponent;
        var sourceProperty = host.GetProperty(templateBinding.Path);
        if (sourceProperty == null) return;

        component.SetTriggerValue(targetProperty, host.GetValue(sourceProperty), setter);

        void OnHostPropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
        {
            if (e.Property == sourceProperty) component.SetTriggerValue(targetProperty, e.NewValue, setter);
        }

        host.PropertyChanged += OnHostPropertyChanged;
        _applied[setter] = (component, () =>
        {
            host.PropertyChanged -= OnHostPropertyChanged;
            component.ClearTriggerValue(targetProperty, setter);
        });
    }

    private void RemoveSetter(ISetter setter)
    {
        var had = _applied.Remove(setter, out var applied);
        var target = had ? applied.Target : null;
        if (had) applied.Teardown();

        TriggerProbe.NoteRemoval(_trigger, Context?.HostComponent, setter, had, target);
    }
}
