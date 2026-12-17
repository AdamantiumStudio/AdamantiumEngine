using System;
using System.ComponentModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Serialization;
using Adamantium.MVVM;

namespace Adamantium.ECS.Components;

/// <summary>Some of a component's settings, an object of their own the component has for as long as it lives - and may
/// have objects like it in turn. A change in it counts as the component's, and a scene keeps it with the component, as
/// <see cref="XmlSerializer"/> writes it. Its lists are made by <see cref="MakeList{T}"/>: any other is not copied apart.
/// </summary>
public abstract class ComponentSettings : AdamantiumViewModel
{
    internal event Action Changed;

    [XmlIgnore]
    [Browsable(false)]
    public long ChangeCount { get; private set; }

    protected override void RaisePropertyChanged([CallerMemberName] string propertyName = "")
    {
        base.RaisePropertyChanged(propertyName);
        NoteChanged();
    }

    /// <summary>Sets <paramref name="field"/>, settings these have as a part, and raises the change if they are others:
    /// true then. A change in the part counts as theirs from then on.</summary>
    protected bool SetSettings<T>(ref T field, T value, [CallerMemberName] string propertyName = "")
        where T : ComponentSettings
    {
        if (!Replace(ref field, value, NoteChanged))
            return false;

        RaisePropertyChanged(propertyName);
        return true;
    }

    /// <summary>An empty list of settings these have as a part: a change in it, or in an item of it, counts as theirs.
    /// </summary>
    protected ComponentSettingsList<T> MakeList<T>() where T : ComponentSettings
    {
        var list = new ComponentSettingsList<T>();
        list.Changed += NoteChanged;
        return list;
    }

    // By reference, not by value: settings equal to those there are still another object, with changes of its own.
    internal static bool Replace<T>(ref T field, T value, Action changed) where T : ComponentSettings
    {
        if (ReferenceEquals(field, value))
            return false;

        if (field != null)
            field.Changed -= changed;

        field = value;
        if (value != null)
            value.Changed += changed;

        return true;
    }

    /// <summary>Takes on the values of <paramref name="other"/>, settings of the same type - those a scene keeps. Their
    /// parts take on its parts' and stay the objects they are.</summary>
    public void CopyFrom(ComponentSettings other)
    {
        ArgumentNullException.ThrowIfNull(other);
        foreach (var property in GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || property.GetIndexParameters().Length != 0 ||
                property.IsDefined(typeof(XmlIgnoreAttribute)))
                continue;

            var value = property.GetValue(other);
            if (value is IComponentSettingsList items)
                ((IComponentSettingsList)property.GetValue(this)).CopyFrom(items);
            else if (value is ComponentSettings part && property.GetValue(this) is ComponentSettings own &&
                     own.GetType() == part.GetType())
                own.CopyFrom(part);
            else if (property.SetMethod is { IsPublic: true })
                property.SetValue(this, (value as ComponentSettings)?.MakeCopy() ?? value);
        }
    }

    internal ComponentSettings MakeCopy()
    {
        var copy = (ComponentSettings)Activator.CreateInstance(GetType());
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>Something in these settings or a part of them changed: called before whoever has them is told.</summary>
    protected virtual void OnChanged()
    {
    }

    private void NoteChanged()
    {
        ChangeCount++;
        OnChanged();
        Changed?.Invoke();
    }
}
