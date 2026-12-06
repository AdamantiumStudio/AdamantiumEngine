using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Resources.Triggers;

/// <summary>Active only while ALL of a <see cref="MultiTrigger"/>'s conditions hold at once. Watches every condition
/// property on the host and re-evaluates the AND of them on any change.</summary>
internal sealed class MultiTriggerActivator : TriggerActivatorBase
{
    private readonly (AdamantiumProperty Property, object TypedValue)[] _conditions;

    public MultiTriggerActivator(ITriggerExecutionContext context, MultiTrigger blueprint) : base(context, blueprint)
    {
        var host = context.HostComponent;
        // A condition naming no property is a mistake, and says so; one naming a property this host has not is the
        // ordinary case of a selector's condition on another kind of control, and stays quiet.
        foreach (var condition in blueprint.Conditions)
        {
            if (string.IsNullOrEmpty(condition.Property))
            {
                Serilog.Log.Logger.Warning("Trigger: a MultiTrigger on {Host} has a Condition with no Property, so it never holds",
                    host.GetType().Name);
                return;
            }
        }

        // An unresolvable condition leaves _conditions null: the trigger is inert.
        _conditions = Condition.Resolve(blueprint.Conditions, host);
    }

    public override void Activate()
    {
        if (_conditions == null) return;
        Context.HostComponent.PropertyChanged += OnPropertyChanged;
        Evaluate();
    }

    public override void Deactivate()
    {
        if (_conditions == null) return;
        Context.HostComponent.PropertyChanged -= OnPropertyChanged;
        TearDown();
    }

    private void OnPropertyChanged(object sender, AdamantiumPropertyChangedEventArgs e)
    {
        foreach (var condition in _conditions)
        {
            if (e.Property == condition.Property)
            {
                Evaluate();
                return;
            }
        }
    }

    private void Evaluate() => ApplyState(Condition.AllHold(_conditions, Context.HostComponent));
}
