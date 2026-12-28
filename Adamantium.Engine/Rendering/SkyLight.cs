using Adamantium.Graphics.Core;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>A sky a derived scene's processor draws its own way, as the scene's physically based surfaces take their
/// light from it in place of the ambient light. <see cref="Version"/> grows with every other look of the sky: the views
/// of a scene share one environment map, made of the newest.</summary>
/// <param name="Cube">The sky along each way, in linear light, laid out as a cube file is - +Y up, +X right, +Z ahead -
/// on the view's device, all its levels filled.</param>
/// <param name="Source">What the sky is of, the same for every view of it.</param>
/// <param name="Version">Which look of the sky the cube holds.</param>
public sealed record SkyLight(ITexture Cube, object Source, long Version)
{
    /// <summary>The light surfaces have from every side besides the sky's, linear, as bright as a sky of it all round
    /// would be: mirrored by none. A night's ground is seen by it under a sky as dark as a night's.</summary>
    public Vector3F LightBesides { get; init; }

    /// <summary>How many times as bright as the cube the light is now, for what comes and goes from frame to frame - a
    /// flash of lightning: nothing is made anew for it.</summary>
    public float Strength { get; init; } = 1;
}
