using System;

namespace Adamantium.MVVM;

/// <summary>Emits change notification: a property for a field, or the body of a <c>partial</c> property, plus
/// <c>OnXChanging</c>/<c>OnXChanged</c> hooks. The class must be an <see cref="AdamantiumViewModel"/> or <c>[ViewModel]</c>.</summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property)]
public sealed class BindableAttribute : Attribute
{
    /// <summary>Emits the hooks as empty <c>protected virtual</c> methods instead of <c>partial</c> ones, so a derived
    /// class can override them.</summary>
    public bool Overridable { get; set; }

    /// <summary>Name of a method <c>T Method(T value)</c> that returns the value the property takes instead of the one
    /// set: a value limited to its bounds, or the current one to refuse it. The hooks get the value it returns. When it
    /// returns other than what was set, the change is raised even if the property did not change, so a two-way binding
    /// takes the real value back.</summary>
    public string Coerce { get; set; }

    /// <summary>Compares the old and the new value by reference instead of by <c>Equals</c>: a new instance that
    /// equals the old one, such as a record of the same values, is still a change. For reference types only.</summary>
    public bool ComparesByReference { get; set; }
}
