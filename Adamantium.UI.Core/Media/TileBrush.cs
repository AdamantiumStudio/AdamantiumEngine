using Adamantium.Mathematics;

namespace Adamantium.UI.Core.Media;

/// <summary>Paints with content laid out as tiles, composing in order: <see cref="Viewbox"/> (which part),
/// <see cref="Viewport"/> (where), <see cref="Stretch"/> with alignment (fit), <see cref="TileMode"/> (repeat).</summary>
public abstract class TileBrush : Brush
{
    /// <summary>Whether the picture is laid down ONCE (fitted by <see cref="Stretch"/>) or REPEATED across the shape.
    /// Tiling is what lets a small texture dress a large surface without being stretched into mush; the Flip modes
    /// mirror every other copy, which makes even a picture that was never drawn to tile meet itself seamlessly.</summary>
    public static readonly AdamantiumProperty TileModeProperty = AdamantiumProperty.Register(nameof(TileMode),
        typeof(TileMode), typeof(TileBrush), new PropertyMetadata(TileMode.None, PropertyMetadataOptions.AffectsPaint));

    /// <summary>How the content is fitted to its tile. <see cref="Media.Stretch.Fill"/> takes the whole tile and ignores
    /// the aspect ratio; <c>Uniform</c> fits the content inside and leaves the rest of the tile empty;
    /// <c>UniformToFill</c> covers the tile and crops the overflow; <c>None</c> uses the content's own size.</summary>
    public static readonly AdamantiumProperty StretchProperty = AdamantiumProperty.Register(nameof(Stretch),
        typeof(Stretch), typeof(TileBrush), new PropertyMetadata(Stretch.Fill, PropertyMetadataOptions.AffectsPaint));

    /// <summary>Where the content sits horizontally in its tile when <see cref="Stretch"/> leaves room.</summary>
    public static readonly AdamantiumProperty AlignmentXProperty = AdamantiumProperty.Register(nameof(AlignmentX),
        typeof(AlignmentX), typeof(TileBrush), new PropertyMetadata(AlignmentX.Center, PropertyMetadataOptions.AffectsPaint));

    /// <summary>Where the content sits vertically in its tile when <see cref="Stretch"/> leaves room.</summary>
    public static readonly AdamantiumProperty AlignmentYProperty = AdamantiumProperty.Register(nameof(AlignmentY),
        typeof(AlignmentY), typeof(TileBrush), new PropertyMetadata(AlignmentY.Center, PropertyMetadataOptions.AffectsPaint));

    /// <summary>One tile's rectangle in the FILLED shape. The default (0,0,1,1) relative is one tile covering the whole
    /// shape, so a brush that says nothing behaves as a single stretched copy.</summary>
    public static readonly AdamantiumProperty ViewportProperty = AdamantiumProperty.Register(nameof(Viewport),
        typeof(Rect), typeof(TileBrush), new PropertyMetadata(new Rect(0, 0, 1, 1), PropertyMetadataOptions.AffectsPaint));

    /// <summary>Whether <see cref="Viewport"/> is a fraction of the shape or logical pixels.</summary>
    public static readonly AdamantiumProperty ViewportUnitsProperty = AdamantiumProperty.Register(nameof(ViewportUnits),
        typeof(BrushMappingMode), typeof(TileBrush),
        new PropertyMetadata(BrushMappingMode.RelativeToBoundingBox, PropertyMetadataOptions.AffectsPaint));

    /// <summary>The part of the CONTENT one tile shows. The default (0,0,1,1) relative is the whole thing; a smaller
    /// rectangle is how one sprite is cut out of a sheet without slicing the file.</summary>
    public static readonly AdamantiumProperty ViewboxProperty = AdamantiumProperty.Register(nameof(Viewbox),
        typeof(Rect), typeof(TileBrush), new PropertyMetadata(new Rect(0, 0, 1, 1), PropertyMetadataOptions.AffectsPaint));

    /// <summary>Whether <see cref="Viewbox"/> is a fraction of the content or its own units (pixels for a picture).</summary>
    public static readonly AdamantiumProperty ViewboxUnitsProperty = AdamantiumProperty.Register(nameof(ViewboxUnits),
        typeof(BrushMappingMode), typeof(TileBrush),
        new PropertyMetadata(BrushMappingMode.RelativeToBoundingBox, PropertyMetadataOptions.AffectsPaint));

    /// <summary>Turns the whole TILE GRID, in degrees. Distinct from a rotation written inside the content: that one
    /// turns what a tile shows and leaves the grid square, this one lays the tiles on the diagonal - which is what
    /// makes a straight hatch out of a straight stripe.</summary>
    public static readonly AdamantiumProperty RotationAngleProperty = AdamantiumProperty.Register(nameof(RotationAngle),
        typeof(double), typeof(TileBrush), new PropertyMetadata(0.0, PropertyMetadataOptions.AffectsPaint));

    /// <summary>What <see cref="RotationAngle"/> turns about, as a fraction of ONE TILE - so the default is the tile's
    /// own middle. A tile's own center rather than the shape's because that is the one that shows: an endless grid
    /// looks the same turned about any point, but a SINGLE copy turned about the shape's center swings away across it
    /// instead of spinning where it lies.</summary>
    public static readonly AdamantiumProperty RotationCenterProperty = AdamantiumProperty.Register(nameof(RotationCenter),
        typeof(Vector2<double>), typeof(TileBrush), new PropertyMetadata(new Vector2<double>(0.5, 0.5), PropertyMetadataOptions.AffectsPaint));

    /// <summary>Multiplied into every sampled pixel. White (the default) draws the content as it is; a color tints it,
    /// which is how one grayscale skin serves several themes.</summary>
    public static readonly AdamantiumProperty TintProperty = AdamantiumProperty.Register(nameof(Tint),
        typeof(Color), typeof(TileBrush), new PropertyMetadata(Colors.White, PropertyMetadataOptions.AffectsPaint));

    public double RotationAngle
    {
        get => GetValue<double>(RotationAngleProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(RotationAngleProperty, value);
        }
    }

    public Vector2<double> RotationCenter
    {
        get => GetValue<Vector2<double>>(RotationCenterProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(RotationCenterProperty, value);
        }
    }

    public TileMode TileMode
    {
        get => GetValue<TileMode>(TileModeProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(TileModeProperty, value);
        }
    }

    public Stretch Stretch
    {
        get => GetValue<Stretch>(StretchProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(StretchProperty, value);
        }
    }

    public AlignmentX AlignmentX
    {
        get => GetValue<AlignmentX>(AlignmentXProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(AlignmentXProperty, value);
        }
    }

    public AlignmentY AlignmentY
    {
        get => GetValue<AlignmentY>(AlignmentYProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(AlignmentYProperty, value);
        }
    }

    public Rect Viewport
    {
        get => GetValue<Rect>(ViewportProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(ViewportProperty, value);
        }
    }

    public BrushMappingMode ViewportUnits
    {
        get => GetValue<BrushMappingMode>(ViewportUnitsProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(ViewportUnitsProperty, value);
        }
    }

    public Rect Viewbox
    {
        get => GetValue<Rect>(ViewboxProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(ViewboxProperty, value);
        }
    }

    public BrushMappingMode ViewboxUnits
    {
        get => GetValue<BrushMappingMode>(ViewboxUnitsProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(ViewboxUnitsProperty, value);
        }
    }

    public Color Tint
    {
        get => GetValue<Color>(TintProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(TintProperty, value);
        }
    }

    internal static readonly AdamantiumProperty ColorAdjustmentProperty = AdamantiumProperty.Register(
        nameof(ColorAdjustment), typeof(Vector4F), typeof(TileBrush),
        new PropertyMetadata(default(Vector4F), PropertyMetadataOptions.AffectsPaint));

    internal Vector4F ColorAdjustment
    {
        get => GetValue<Vector4F>(ColorAdjustmentProperty);
        set
        {
            if (IsFrozen)
            {
                return;
            }

            SetValue(ColorAdjustmentProperty, value);
        }
    }

    /// <summary>A print lays its content as tiles of a picture or a drawing; whether that content can be printed is the
    /// print's to ask of the content.</summary>
    public override PrintForm PrintForm => PrintForm.Vector;

    /// <summary>What this brush paints with, as the render path wants it. Every tile brush has content and the paths
    /// that sample it care only THAT there is some - so they ask here rather than testing for each brush in turn, which
    /// is how a new one would silently draw nothing.</summary>
    public abstract Imaging.ImageSource ContentSource { get; }

    /// <summary>The content's own size, in its own units. A picture's is its PIXELS - <c>ImageSource.Width</c> is
    /// already scaled by its DPI, and fitting against that stretches a high-DPI image; a vector's own bounds ARE its
    /// natural size. Zero when there is no content yet, which every consumer must read as "nothing to draw".</summary>
    public virtual Size<double> ContentSize => ContentSource switch
    {
        Imaging.BitmapSource bitmap => new Size<double>(bitmap.PixelWidth, bitmap.PixelHeight),
        null => default,
        var source => new Size<double>(source.Width, source.Height)
    };

    /// <summary>Copy this brush's tiling onto <paramref name="clone"/>. Subclasses call it from their own clone so the
    /// eight properties above are never half-copied - the frozen snapshot is what the render path reads, and a missing
    /// one there is a brush that paints differently on screen than it does in markup.</summary>
    protected void CopyTilingTo(TileBrush clone)
    {
        clone.TileMode = TileMode;
        clone.Stretch = Stretch;
        clone.AlignmentX = AlignmentX;
        clone.AlignmentY = AlignmentY;
        clone.Viewport = Viewport;
        clone.ViewportUnits = ViewportUnits;
        clone.Viewbox = Viewbox;
        clone.ViewboxUnits = ViewboxUnits;
        clone.RotationAngle = RotationAngle;
        clone.RotationCenter = RotationCenter;
        clone.Tint = Tint;
        clone.ColorAdjustment = ColorAdjustment;
        clone.Opacity = Opacity;
    }
}
