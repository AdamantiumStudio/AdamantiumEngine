using System;

namespace Adamantium.MVVM.Tests;

/// <summary>[Bindable] with Coerce - a value kept within bounds, a value refused - and with ComparesByReference, on
/// partial properties and on a field.</summary>
public partial class CoercedViewModel : AdamantiumViewModel
{
    [Bindable(Coerce = nameof(KeepWithinOne))]
    public partial double Level { get; set; }

    [Bindable(Coerce = nameof(RefuseNone))]
    private string _name;

    [Bindable(ComparesByReference = true)]
    public partial Sample Sample { get; set; }

    public double LevelChangingTo { get; private set; } = double.NaN;

    partial void OnLevelChanging(double value) => LevelChangingTo = value;

    private static double KeepWithinOne(double value) => Math.Clamp(value, 0, 1);

    private string RefuseNone(string value) => value ?? Name;
}

public sealed record Sample(int Value);
