using System.Collections.Generic;
using Adamantium.UI.Core.Data;

namespace Adamantium.UI.Core.Resources.Triggers;

/// <summary>One test of a multi-condition trigger (the WPF Condition): a <see cref="MultiTrigger"/>'s is a property of the
/// host, <see cref="Property"/>; a <see cref="MultiDataTrigger"/>'s is a <see cref="Binding"/> - on its data, a property of
/// an ancestor, of the host itself. <see cref="Value"/>
/// is read as the type of what it is compared with, as a <see cref="PropertyTrigger"/>'s or a <see cref="DataTrigger"/>'s.</summary>
public class Condition
{
    /// <summary>The host's property a <see cref="MultiTrigger"/> tests.</summary>
    public string Property { get; set; }

    /// <summary>What a <see cref="MultiDataTrigger"/> tests: any binding, as a <see cref="DataTrigger"/>'s.</summary>
    public BindingBase Binding { get; set; }

    public object Value { get; set; }

    /// <summary>The host's properties the conditions test, each with its value read as that property's type; null when
    /// one names a property the host has not - a selector's condition on another kind of control - so they never hold.
    /// </summary>
    internal static (AdamantiumProperty Property, object TypedValue)[] Resolve(IEnumerable<Condition> conditions,
        IAdamantiumComponent host)
    {
        List<(AdamantiumProperty, object)> resolved = [];
        foreach (var condition in conditions)
        {
            var property = string.IsNullOrEmpty(condition.Property) ? null : host.GetProperty(condition.Property);
            if (property == null)
            {
                return null;
            }

            resolved.Add((property, TypeCastFactory.CastFromString(condition.Value, property.PropertyType)));
        }

        return resolved.Count > 0 ? resolved.ToArray() : null;
    }

    /// <summary>Whether the host has every value the resolved conditions ask for.</summary>
    internal static bool AllHold((AdamantiumProperty Property, object TypedValue)[] resolved, IAdamantiumComponent host)
    {
        foreach (var condition in resolved)
        {
            if (!Equals(host.GetValue(condition.Property), condition.TypedValue))
            {
                return false;
            }
        }

        return true;
    }
}
