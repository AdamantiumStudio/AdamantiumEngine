using System;

namespace Adamantium.Core.Reflection;

/// <summary>The values of an enum known only while running. <see cref="Enum.GetValues(Type)"/> makes an array of the
/// enum itself, which an application compiled ahead of time may have no code for.</summary>
public static class EnumValues
{
    /// <summary>Gets the values of <paramref name="enumType"/>, in the order <see cref="Enum.GetValues(Type)"/> has.
    /// </summary>
    public static object[] Get(Type enumType)
    {
        var numbers = Enum.GetValuesAsUnderlyingType(enumType);
        var values = new object[numbers.Length];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = Enum.ToObject(enumType, numbers.GetValue(index));
        }

        return values;
    }
}
