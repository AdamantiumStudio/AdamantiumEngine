using System;

namespace Adamantium.Apple.ObjectiveC;

/// <summary>The integers an instance of a class made by <see cref="ObjCClassBuilder"/> has of its own
/// (<see cref="ObjCClassBuilder.AddInteger"/>).</summary>
public static unsafe class ObjCInteger
{
    public static nint Get(IntPtr instance, string name) => *Find(instance, name);

    public static void Set(IntPtr instance, string name, nint value) => *Find(instance, name) = value;

    private static nint* Find(IntPtr instance, string name)
    {
        var variable = ObjCRuntime.GetInstanceVariable(ObjCRuntime.GetClassOf(instance), name);
        return (nint*)((byte*)instance + ObjCRuntime.GetInstanceVariableOffset(variable));
    }
}
