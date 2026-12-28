using System;
using Adamantium.ECS;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>A square of a directional light's shadows as what casts them is drawn into it: seen along the light, all
/// places told along the world's axes from the eye of the camera the frame is drawn for, near the light nearer. How
/// near goes into its target, as <c>Includes/ShadowCaster.fxh</c> says, and into its depth.</summary>
public sealed class ShadowView
{
    // The square's middle in the world along Across, Down and Toward, and the light's axes then.
    private Vector3<double> middle;
    private Vector3<double> placedFrom;

    internal ShadowView(int number, uint side)
    {
        Number = number;
        Side = side;
    }

    /// <summary>Which it is of the light's squares, from 0, the narrowest first.</summary>
    public int Number { get; }

    /// <summary>How many texels a side it has.</summary>
    public uint Side { get; }

    /// <summary>The light's axes in the world: across the square, down it, and toward the light.</summary>
    public Vector3<double> Across { get; private set; }

    /// <summary>See <see cref="Across"/>.</summary>
    public Vector3<double> Down { get; private set; }

    /// <summary>See <see cref="Across"/>.</summary>
    public Vector3<double> Toward { get; private set; }

    /// <summary>How far the square reaches from its middle to each side, in meters.</summary>
    public double Reach { get; private set; }

    /// <summary>From the world, told from the eye, to the light's axes.</summary>
    public Matrix4x4F View { get; private set; }

    /// <summary>From there to the target.</summary>
    public Matrix4x4F Projection { get; private set; }

    /// <summary>Both.</summary>
    public Matrix4x4F ViewProjection { get; private set; }

    /// <summary>How far a caster is set back in the target's depth, for <c>ShadowSetBack</c>.</summary>
    public Vector2F SetBack { get; private set; }

    // How far toward the light the square's depth goes from its middle, in meters: what stands farther casts nothing.
    // Away from the light it goes as far as the square reaches, what is past that shading nothing that reads it.
    private const double TowardLight = 3000;

    // How far a surface is set back whatever way it faces, in texels, and at the most.
    private const double LeastSetBack = 0.4;
    private const double MostSetBack = 12;

    // How much of its reach it gives shadows by itself in, the wider one joining in past that (ShadowEdge in
    // Includes/ClusteredLights.fxh, of a side, and the texels read there).
    private const double WholeShare = 0.87;

    /// <summary>Whether it has been placed and drawn: nothing is read of it before.</summary>
    internal bool IsDrawn { get; set; }

    // The square put round a place told from the eye, across a light that shines a way, on whole texels: what stands
    // still has the same shadow as the eye goes about.
    internal void Place(WorldPosition eye, Vector3<double> around, Vector3<double> shines, double reach)
    {
        Toward = -shines;
        placedFrom = eye.ToVector();
        var aside = Math.Abs(Toward.Z) < 0.9 ? Vector3<double>.UnitZ : Vector3<double>.UnitX;
        Across = Vector3<double>.Normalize(Vector3<double>.Cross(Toward, aside));
        Down = Vector3<double>.Cross(Toward, Across);
        Reach = reach;
        var texel = 2 * reach / Side;
        var place = eye.ToVector() + around;
        middle = new Vector3<double>(Math.Round(Vector3<double>.Dot(place, Across) / texel) * texel,
            Math.Round(Vector3<double>.Dot(place, Down) / texel) * texel, Vector3<double>.Dot(place, Toward));
        SetBack = new Vector2F((float)(LeastSetBack * texel / Deep), (float)(MostSetBack * texel / Deep));
        LookFrom(eye);
    }

    /// <summary>The planes, told from the eye the square was placed for, between which something no higher than
    /// <paramref name="height"/> meters casts a shadow that is read, their normals inward: toward the light no farther
    /// than its shadow comes down from, and away from it as far as the square reaches.</summary>
    public (Vector4F Toward, Vector4F Away) PlanesOf(double height)
    {
        // Up is -Y. A light at the horizon or under it casts them from as far as the square's depth goes.
        var steep = Math.Max(-Toward.Y, height / TowardLight);
        var farthest = Math.Min(Reach + height / steep, TowardLight);
        var from = Vector3<double>.Dot(placedFrom, Toward) - middle.Z;
        return (new Vector4F(-Toward.As<float>(), (float)(farthest - from)),
            new Vector4F(Toward.As<float>(), (float)(from + Reach)));
    }

    /// <summary>Whether anything in <paramref name="box"/>, of the world, may cast a shadow into the square.</summary>
    public bool Sees(in BoundingBox<double> box)
    {
        var center = (box.Minimum + box.Maximum) / 2;
        var half = (box.Maximum - box.Minimum) / 2;
        return IsOver(Across, middle.X, center, half, Reach) && IsOver(Down, middle.Y, center, half, Reach)
            && Vector3<double>.Dot(center, Toward) + ReachOf(half, Toward) > middle.Z - Reach;
    }

    // Whether all of a box, of the world, takes its shadow from the square alone, far enough from its edges.
    internal bool Holds(in BoundingBox<double> box)
    {
        var center = (box.Minimum + box.Maximum) / 2;
        var half = (box.Maximum - box.Minimum) / 2;
        var room = Reach * WholeShare;
        return IsWithin(Across, middle.X, center, half, room) && IsWithin(Down, middle.Y, center, half, room)
            && IsWithin(Toward, middle.Z, center, half, room);
    }

    // How far the eye has gone since it was placed, in meters.
    internal double OffFrom(WorldPosition eye) => (eye.ToVector() - placedFrom).Length();

    // As the shaders read it for a camera, which may stand elsewhere than the one it was drawn for.
    internal ShadowCascade ReadBy(WorldPosition eye, in Matrix4x4F view, uint map)
    {
        var from = eye.ToVector();
        return new ShadowCascade
        {
            Across = Row(Across, 0.5 / Reach, (Vector3<double>.Dot(from, Across) - middle.X) * 0.5 / Reach + 0.5, view),
            Down = Row(Down, 0.5 / Reach, (Vector3<double>.Dot(from, Down) - middle.Y) * 0.5 / Reach + 0.5, view),
            Near = Row(Toward, 1 / Deep, NearOf(from), view),
            Map = map,
            Side = Side,
            Between = new Vector2F(0, (float)(2 * Reach / Deep))
        };
    }

    private double Deep => TowardLight + Reach;

    // The depth is reversed: the nearer the light, the greater.
    private double NearOf(Vector3<double> place) =>
        (Vector3<double>.Dot(place, Toward) - middle.Z + Reach) / Deep;

    private static Vector4F Row(Vector3<double> axis, double scale, double past, in Matrix4x4F view) =>
        new(Vector3F.TransformNormal(axis.As<float>(), view) * (float)scale, (float)past);

    private static double ReachOf(Vector3<double> half, Vector3<double> along) =>
        half.X * Math.Abs(along.X) + half.Y * Math.Abs(along.Y) + half.Z * Math.Abs(along.Z);

    private static bool IsOver(Vector3<double> along, double at, Vector3<double> center, Vector3<double> half,
        double reach) => Math.Abs(Vector3<double>.Dot(center, along) - at) <= reach + ReachOf(half, along);

    private static bool IsWithin(Vector3<double> along, double at, Vector3<double> center, Vector3<double> half,
        double reach) => Math.Abs(Vector3<double>.Dot(center, along) - at) + ReachOf(half, along) <= reach;

    private void LookFrom(WorldPosition eye)
    {
        var from = eye.ToVector();
        var view = Matrix4x4F.Identity;
        view.M11 = (float)Across.X;
        view.M21 = (float)Across.Y;
        view.M31 = (float)Across.Z;
        view.M12 = (float)Down.X;
        view.M22 = (float)Down.Y;
        view.M32 = (float)Down.Z;
        view.M13 = (float)Toward.X;
        view.M23 = (float)Toward.Y;
        view.M33 = (float)Toward.Z;
        var projection = Matrix4x4F.Identity;
        projection.M11 = (float)(1 / Reach);
        projection.M22 = (float)(1 / Reach);
        projection.M33 = (float)(1 / Deep);
        projection.M41 = (float)((Vector3<double>.Dot(from, Across) - middle.X) / Reach);
        projection.M42 = (float)((Vector3<double>.Dot(from, Down) - middle.Y) / Reach);
        projection.M43 = (float)NearOf(from);
        View = view;
        Projection = projection;
        ViewProjection = view * projection;
    }
}
