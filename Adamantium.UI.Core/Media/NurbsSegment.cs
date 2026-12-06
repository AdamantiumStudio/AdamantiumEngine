using Adamantium.Mathematics;
using Adamantium.UI.Core.Collections;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Media;

public class NurbsSegment : BSplineSegment
{
    public NurbsSegment()
    {
        
    }

    public NurbsSegment(IEnumerable<Vector2<double>> points, bool isUniform, bool useCustomDegree, int degree, bool isStroked)
    {
        Points = new PointsCollection(points);
        IsUniform = isUniform;
        UseCustomDegree = useCustomDegree;
        CustomDegree = degree;
        IsStroked = isStroked;
    }
    
    public static readonly AdamantiumProperty IsUniformProperty =
        AdamantiumProperty.Register(nameof(IsUniform), typeof(bool), typeof(NurbsSegment),
            new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender));
    
    public static readonly AdamantiumProperty UseCustomDegreeProperty =
        AdamantiumProperty.Register(nameof(UseCustomDegree), typeof(bool), typeof(NurbsSegment),
            new PropertyMetadata(false, PropertyMetadataOptions.AffectsRender));
    
    public static readonly AdamantiumProperty CustomDegreeProperty =
        AdamantiumProperty.Register(nameof(CustomDegree), typeof(Int32), typeof(NurbsSegment),
            new PropertyMetadata(default(Int32), PropertyMetadataOptions.AffectsRender, CustomDegreeCoerceCallback));

    private static object CustomDegreeCoerceCallback(AdamantiumComponent a, object baseValue)
    {
        var customDegree = (Int32)baseValue;
        if (a is NurbsSegment nurbs)
        {
            return nurbs.CheckCustomDegree(customDegree);
        }

        return baseValue;
    }

    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        CustomDegree = CheckCustomDegree(CustomDegree);
        base.OnPropertyChanged(e);
    }

    public bool IsUniform
    {
        get => GetValue<bool>(IsUniformProperty);
        set => SetValue(IsUniformProperty, value);
    }
    
    public bool UseCustomDegree
    {
        get => GetValue<bool>(UseCustomDegreeProperty);
        set => SetValue(UseCustomDegreeProperty, value);
    }
    
    public Int32 CustomDegree
    {
        get => GetValue<Int32>(CustomDegreeProperty);
        set => SetValue(CustomDegreeProperty, value);
    }

    private Int32 CheckCustomDegree(Int32 currentDegree)
    {
        if (Points == null) return currentDegree;

        if (currentDegree < 0)
        {
            return 0;
        }
        else if (currentDegree > Points.Count)
        {
            return Points.Count;
        }

        return currentDegree;
    }

    public override PathSegment Clone() => new NurbsSegment
    {
        Points = Copied(Points), IsUniform = IsUniform, UseCustomDegree = UseCustomDegree, CustomDegree = CustomDegree,
        IsStroked = IsStroked,
    };

    internal override Vector2<double>[] ProcessSegment(Vector2<double> currentPoint)
    {
        Vector2<double>[] controls = [currentPoint, .. Points];
        if (controls.Length < 2)
        {
            return [];
        }

        var degree = UseCustomDegree ? Math.Clamp(CustomDegree, 1, controls.Length - 1) : controls.Length - 1;
        var dense = new List<Vector2<double>>();
        MathHelper.Curves.AppendNurbs<double>(controls, [], degree, IsUniform, 256, dense);
        return ResampledEvenly(dense);
    }

    
}