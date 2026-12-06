using System;
using Adamantium.Mathematics;

namespace Adamantium.UI.Core.Media;

/// <summary>A <see cref="Transform"/>'s values as plain data plus the matrix they compose to, so the render thread can
/// compose without reading properties. <see cref="Transform"/> uses the same code.</summary>
public struct TransformValues
{
    public double ScaleX;
    public double ScaleY;
    public double RotationAngle;
    public double RotationX;
    public double RotationY;
    public double Perspective;
    public double RotationCenterX;
    public double RotationCenterY;
    public double TranslateX;
    public double TranslateY;
    public double ShiftX;
    public double ShiftY;
    public double SkewX;
    public double SkewY;

    /// <summary>A matrix given whole - a <see cref="MatrixTransform"/>'s - applied before the values; null for none.</summary>
    public Matrix4x4<double>? Matrix;

    public static TransformValues Identity => new() { ScaleX = 1.0, ScaleY = 1.0 };

    /// <summary>Override the member <paramref name="property"/> names. This is how the compositor applies one animated track
    /// to its captured base values, each frame, without a property-system write. Unknown properties are ignored - a curve
    /// only reaches here once <see cref="Animation.AnimationChannels"/> has said every track is a Transform property.</summary>
    public void Set(AdamantiumProperty property, double value)
    {
        if (property == Transform.ScaleXProperty) ScaleX = value;
        else if (property == Transform.ScaleYProperty) ScaleY = value;
        else if (property == Transform.RotationAngleProperty) RotationAngle = value;
        else if (property == Transform.RotationXProperty) RotationX = value;
        else if (property == Transform.RotationYProperty) RotationY = value;
        else if (property == Transform.PerspectiveProperty) Perspective = value;
        else if (property == Transform.RotationCenterXProperty) RotationCenterX = value;
        else if (property == Transform.RotationCenterYProperty) RotationCenterY = value;
        else if (property == Transform.TranslateXProperty) TranslateX = value;
        else if (property == Transform.TranslateYProperty) TranslateY = value;
        else if (property == Transform.ShiftXProperty) ShiftX = value;
        else if (property == Transform.ShiftYProperty) ShiftY = value;
        else if (property == Transform.SkewXProperty) SkewX = value;
        else if (property == Transform.SkewYProperty) SkewY = value;
    }

    /// <summary>Compose these values into the transform matrix. Pure: no property reads, no shared state.
    /// <see cref="ShiftX"/>/<see cref="ShiftY"/> are left out: they need the owner's size.</summary>
    public readonly Matrix4x4<double> ToMatrix()
    {
        // Z scale MUST be 1: the two-arg ctor left it 0, which zeroed the matrix's Z row (M33 = 0) - harmless for the
        // flat z=0 quads' positions, but the perspective sandwich below computes its w-term THROUGH M33
        // (M34 = M33 * -1/d), so the whole 3D depth silently collapsed to an affine tilt.
        var scaling = new Vector3<double>(ScaleX, ScaleY, 1);
        var translation = new Vector3<double>((float)TranslateX, (float)TranslateY, 0);
        var rotationCenter = new Vector3<double>((float)RotationCenterX, (float)RotationCenterY, 0);
        var scalingCenter = Vector3<double>.Zero;
        var scalingRotation = Quaternion<double>.Identity;

        // Z spin (the classic 2D angle) composed with the 3D X/Y rotations (pitch/yaw) - one quaternion, rotated around
        // the same center, so the 2D-only case is bit-identical to before (RotationX/Y = 0 -> pure UnitZ rotation).
        var rotation = Quaternion.CreateFromYawPitchRoll<double>(
            double.DegreesToRadians(RotationY),
            double.DegreesToRadians(RotationX),
            double.DegreesToRadians(RotationAngle));

        var matrix = Matrix4x4.CreateTransformation(scalingCenter, scalingRotation, scaling, rotationCenter, rotation, translation);

        var toCenter = Matrix4x4.CreateTranslation<double>(-(float)RotationCenterX, -(float)RotationCenterY, 0);
        var fromCenter = Matrix4x4.CreateTranslation<double>((float)RotationCenterX, (float)RotationCenterY, 0);

        // SHEAR, around the same center and applied FIRST - in the element's own space, before scale/rotate/translate.
        // Row-vector convention (v * M), so x' = x + y*tan(SkewX) is M21 and y' = y + x*tan(SkewY) is M12. WPF splits this
        // into a separate SkewTransform whose place is whatever a TransformGroup says; here the order is fixed, and
        // innermost is the one that reads as "italicize this element" rather than "shear the world it sits in".
        if (SkewX != 0 || SkewY != 0)
        {
            var skew = Matrix4x4<double>.Identity;
            skew.M21 = Math.Tan((float)double.DegreesToRadians(SkewX));
            skew.M12 = Math.Tan((float)double.DegreesToRadians(SkewY));
            matrix = toCenter * skew * fromCenter * matrix;
        }

        // Perspective foreshortening around the rotation center: w' = 1 - z/d, so points rotated toward the viewer
        // (negative z) grow and away shrink - the WPF-3D-tile look. Off (affine) when Perspective is 0. Composed as
        // T(-c) * M34(-1/d) * T(c) AFTER the affine transform: depth produced by the rotation feeds the divide.
        var d = Perspective;
        if (d > 0)
        {
            var persp = Matrix4x4<double>.Identity;
            persp.M34 = -1.0 / d;
            matrix = matrix * toCenter * persp * fromCenter;
        }

        return Matrix is { } given ? given * matrix : matrix;
    }
}
