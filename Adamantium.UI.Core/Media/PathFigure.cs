using System.Collections.Specialized;
using Adamantium.Mathematics;
using Adamantium.UI.Core.RoutedEvents;

namespace Adamantium.UI.Core.Media;

public sealed class PathFigure : AdamantiumComponent
{
    public static readonly AdamantiumProperty IsClosedProperty = AdamantiumProperty.Register(nameof(IsClosed),
        typeof(bool), typeof(PathFigure), new PropertyMetadata(true, PropertyMetadataOptions.AffectsRender));

    public static readonly AdamantiumProperty IsFilledProperty = AdamantiumProperty.Register(nameof(IsFilled),
        typeof(bool), typeof(PathFigure), new PropertyMetadata(true, PropertyMetadataOptions.AffectsRender));
    
    public static readonly AdamantiumProperty StartPointProperty = AdamantiumProperty.Register(nameof(StartPoint),
        typeof(Vector2<double>), typeof(PathFigure),
        new PropertyMetadata(Vector2<double>.Zero, PropertyMetadataOptions.AffectsMeasure));

    public static readonly AdamantiumProperty SegmentsProperty = AdamantiumProperty.Register(nameof(Segments),
        typeof(PathSegmentCollection), typeof(PathFigure),
        new PropertyMetadata(null,
            PropertyMetadataOptions.AffectsMeasure | PropertyMetadataOptions.AffectsParentArrange, SegmentsChangedCallback));
    
    internal List<Vector2<double>> Points { get; }

    public PathFigure()
    {
        Points = new List<Vector2<double>>();
        Segments = new PathSegmentCollection();
    }

    private static void SegmentsChangedCallback(AdamantiumComponent a, AdamantiumPropertyChangedEventArgs e)
    {
        if (a is not PathFigure figure) return;
        
        if (e.OldValue is PathSegmentCollection collection1) collection1.CollectionChanged -= figure.OnCollectionChanged;

        if (e.NewValue is PathSegmentCollection collection2) collection2.CollectionChanged += figure.OnCollectionChanged;
    }

    private void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        RaiseComponentUpdated();
        isSegmentProcessed = false;
    }

    private bool isSegmentProcessed;

    public void ProcessSegments()
    {
        if (isSegmentProcessed) return;
        
        Points.Clear();
        var currentPoint = StartPoint;
        Points.Add(currentPoint);
        foreach (var segment in Segments)
        {
            var pts = segment.ProcessSegment(currentPoint);
            if (pts.Length > 0)
            {
                currentPoint = pts[^1];
                Points.AddRange(pts);
            }
        }

        isSegmentProcessed = true;
    }

    /// <summary>A figure of its own with the same values, its segments cloned.</summary>
    public PathFigure Clone()
    {
        var segments = new PathSegmentCollection();
        foreach (var segment in Segments ?? [])
        {
            segments.Add(segment?.Clone());
        }

        return new PathFigure { StartPoint = StartPoint, IsFilled = IsFilled, IsClosed = IsClosed, Segments = segments };
    }

    /// <summary>Gives the figure to <paramref name="builder"/> as curves.</summary>
    internal void AppendCurves(Curves.PathCurveBuilder builder)
    {
        builder.BeginFigure(StartPoint, IsFilled);
        foreach (var segment in Segments)
        {
            segment.AppendCurves(builder);
        }

        builder.EndFigure(IsClosed);
    }

    public bool IsClosed
    {
        get => GetValue<bool>(IsClosedProperty);
        set => SetValue(IsClosedProperty, value);
    }
    
    public bool IsFilled
    {
        get => GetValue<bool>(IsFilledProperty);
        set => SetValue(IsFilledProperty, value);
    }

    public Vector2<double> StartPoint
    {
        get => GetValue<Vector2<double>>(StartPointProperty);
        set => SetValue(StartPointProperty, value);
    }

    public PathSegmentCollection Segments
    {
        get => GetValue<PathSegmentCollection>(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    protected override void OnPropertyChanged(AdamantiumPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        isSegmentProcessed = false;
    }
}