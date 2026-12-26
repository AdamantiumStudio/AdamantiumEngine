using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Adamantium.Core.TypeParsing;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Serilog;

namespace Adamantium.Engine.Scenes;

/// <summary>Moves a component's data between the component and its scene entry: its public properties with a public
/// getter and setter declared above a given base type, of a type the scene writes as text - numbers,
/// <see cref="bool"/>, strings, enumerations, vectors, quaternions, points of the world, and
/// <see cref="ComponentSettings"/>, whole. A property overridden or hidden counts once, as the most derived type has it.
/// Read back through <see cref="TypeParser"/>, as markup reads its values.
/// The editor moves a component between processes so too: a game's, where the debugger holds it, and its copy.
/// </summary>
public static class ComponentFields
{
    /// <summary>Adds the fields of <paramref name="component"/> declared above <paramref name="below"/> to
    /// <paramref name="values"/>; one named as an attribute the entry has of its own (<paramref name="taken"/>), or
    /// settings that cannot be written, are logged and left out.</summary>
    public static void Write(Component component, Type below, List<SceneValue> values, IReadOnlyCollection<string> taken)
    {
        foreach (var property in ListProperties(component.GetType(), below))
        {
            if (Contains(taken, property.Name))
            {
                Log.Logger.Warning("Scene: {Type}.{Field} is named as the entry's own attribute; it is not saved",
                    component.GetType().FullName, property.Name);
                continue;
            }

            var value = property.GetValue(component);
            if (value is ComponentSettings settings)
                WriteSettings(settings, component, property, values);
            else if (value != null)
                values.Add(new SceneValue(property.Name, Format(value)));
        }
    }

    private static void WriteSettings(ComponentSettings settings, Component component, PropertyInfo property,
        List<SceneValue> values)
    {
        try
        {
            values.Add(new SceneValue(property.Name, SettingsXml.Write(settings, property.PropertyType), true));
        }
        catch (InvalidOperationException exception)
        {
            Log.Logger.Warning("Scene: {Type}.{Field} cannot be written and is left out: {Reason}",
                component.GetType().FullName, property.Name, exception.InnerException?.Message ?? exception.Message);
        }
    }

    /// <summary>Sets <paramref name="values"/> on <paramref name="component"/>; a value saved under a name a property had
    /// before (<see cref="SavedAsAttribute"/>) is that property's; a field the type no longer has, or a value
    /// it cannot take, is logged and left out; the settings it has take on the values, the same objects. A setter that
    /// throws stops it with a <see cref="TargetInvocationException"/>.</summary>
    public static void Read(IReadOnlyList<SceneValue> values, Component component, Type below)
    {
        var properties = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);
        foreach (var property in ListProperties(component.GetType(), below))
        {
            properties[property.Name] = property;
        }

        var typeName = component.GetType().FullName;
        foreach (var value in values)
        {
            if (properties.TryGetValue(value.Name, out var property))
            {
                Read(value, component, property, typeName);
                continue;
            }

            var taken = false;
            foreach (var renamed in properties.Values)
            {
                if (!IsSavedAs(renamed, value.Name))
                    continue;

                taken = true;
                Read(value, component, renamed, typeName);
            }

            if (!taken)
                Log.Logger.Warning("Scene: {Type} has no field {Field}; its value \"{Value}\" is left out",
                    typeName, value.Name, value.Text);
        }
    }

    private static bool IsSavedAs(PropertyInfo property, string name)
    {
        foreach (var former in property.GetCustomAttributes<SavedAsAttribute>())
        {
            if (string.Equals(former.Name, name, StringComparison.Ordinal)) return true;
        }

        return false;
    }

    private static void Read(SceneValue value, Component component, PropertyInfo property, string typeName)
    {
        try
        {
            if (IsSettings(property.PropertyType))
                ReadSettings(value.Text, component, property);
            else
                property.SetValue(component, TypeParser.Parse(value.Text, property.PropertyType));
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or ArgumentException
                                              or InvalidOperationException)
        {
            Log.Logger.Warning("Scene: {Type}.{Field} does not take \"{Value}\": {Reason}",
                typeName, property.Name, value.Text, exception.Message);
        }
    }

    private static void ReadSettings(string text, Component component, PropertyInfo property)
    {
        var settings = SettingsXml.Read(text, property.PropertyType);
        if (property.GetValue(component) is ComponentSettings held && held.GetType() == settings.GetType())
            held.CopyFrom(settings);
        else
            property.SetValue(component, settings);
    }

    private static bool Contains(IReadOnlyCollection<string> names, string name)
    {
        foreach (var each in names)
        {
            if (string.Equals(each, name, StringComparison.Ordinal)) return true;
        }

        return false;
    }

    /// <summary>The fields of <paramref name="type"/> declared above <paramref name="below"/>, those a null value leaves
    /// out of <see cref="Write"/> among them.</summary>
    public static IReadOnlyList<PropertyInfo> ListProperties(Type type, Type below)
    {
        var found = new List<PropertyInfo>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        for (var each = type; each != null && each != below; each = each.BaseType)
        {
            foreach (var property in each.GetProperties(
                         BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0 &&
                    property.GetMethod.IsPublic && property.SetMethod.IsPublic && IsWritten(property.PropertyType) &&
                    names.Add(property.Name))
                {
                    found.Add(property);
                }
            }
        }

        return found;
    }

    private static bool IsWritten(Type type) =>
        type == typeof(string) || type == typeof(bool) || type.IsEnum || IsNumber(type) || IsSettings(type) ||
        type == typeof(Vector2<float>) || type == typeof(Vector2<double>) ||
        type == typeof(Vector3<float>) || type == typeof(Vector3<double>) || type == typeof(WorldPosition) ||
        type == typeof(Vector4<float>) || type == typeof(Vector4<double>) ||
        type == typeof(Quaternion<float>) || type == typeof(Quaternion<double>);

    private static bool IsSettings(Type type) => type.IsSubclassOf(typeof(ComponentSettings)) && !type.IsAbstract;

    private static bool IsNumber(Type type) =>
        type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong) ||
        type == typeof(short) || type == typeof(ushort) || type == typeof(byte) || type == typeof(sbyte) ||
        type == typeof(float) || type == typeof(double) || type == typeof(decimal);

    private static string Format(object value) => value switch
    {
        string text => text,
        bool flag => flag ? "True" : "False",
        Enum kind => kind.ToString(),
        Vector2<float> v => SceneText.Format(v),
        Vector2<double> v => SceneText.Format(v),
        Vector3<float> v => SceneText.Format(v),
        Vector3<double> v => SceneText.Format(v),
        WorldPosition point => SceneText.Format(point.ToVector()),
        Vector4<float> v => SceneText.Format(v),
        Vector4<double> v => SceneText.Format(v),
        Quaternion<float> q => SceneText.Format(q),
        Quaternion<double> q => SceneText.Format(q),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString()
    };
}
