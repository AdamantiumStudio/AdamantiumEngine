using System;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.Foundation;

/// <summary>Reads an NSSet.</summary>
public static class NSSet
{
    private static readonly IntPtr AllObjectsSelector = ObjCRuntime.RegisterSelector("allObjects");

    /// <summary>The objects of a set in no order, as an NSArray; autoreleased.</summary>
    public static IntPtr ToArray(IntPtr set) => NSObject.Send(set, AllObjectsSelector);
}
