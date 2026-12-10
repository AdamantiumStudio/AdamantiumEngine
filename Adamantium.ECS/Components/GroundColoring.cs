using Adamantium.Mathematics;

namespace Adamantium.ECS.Components;

/// <summary>How a generated ground colors itself pixel by pixel (<see cref="Material.GroundColoring"/>): grass to earth by
/// height, sand along the sea, rock where steep, snow where it lies - and its surface layers' shares the same way, in the
/// order grass, earth, rock, snow. The height is the alpha of the material's normal map, in metres over
/// <see cref="SeaLevel"/>; the slope its normal's from the ground's up (<see cref="Material.GroundCenter"/>). The colors
/// are in linear light. One serves every piece of a ground; the physical model only.</summary>
public sealed class GroundColoring
{
    /// <summary>The color of low ground.</summary>
    public Vector3F Grass { get; init; }

    /// <summary>The color of high ground, from <see cref="Earthen"/> on.</summary>
    public Vector3F Earth { get; init; }

    /// <summary>The color of steep ground, from <see cref="Rocky"/> on.</summary>
    public Vector3F Rock { get; init; }

    /// <summary>The color of the highest ground, from <see cref="Snowy"/> on.</summary>
    public Vector3F Snow { get; init; }

    /// <summary>The color of the ground along the sea, within <see cref="Sandy"/>.</summary>
    public Vector3F Sand { get; init; }

    /// <summary>How far the ground reaches up or down, in metres: the heights below are shares of it.</summary>
    public float Reach { get; init; }

    /// <summary>The share of <see cref="Reach"/> where grass begins to turn to earth, and where it is all earth.</summary>
    public Vector2F Earthen { get; init; }

    /// <summary>The share of <see cref="Reach"/> where snow begins to lie, and where it lies wholly.</summary>
    public Vector2F Snowy { get; init; }

    /// <summary>The steepness - one less the cosine of the slope - where rock begins to show, and where it is all rock.
    /// </summary>
    public Vector2F Rocky { get; init; }

    /// <summary>The steepness where snow begins to slide off, and where none holds.</summary>
    public Vector2F SnowSlides { get; init; }

    /// <summary>How high over the sea sand lies wholly, and where it is gone, in metres; none without a sea.</summary>
    public Vector2F Sandy { get; init; }

    /// <summary>The sea's level, in metres: what the heights in the normal map are over. Nought without a sea.</summary>
    public float SeaLevel { get; init; }

    /// <summary>Whether the ground has a sea, along which sand lies.</summary>
    public bool HasSea { get; init; }

    /// <summary>The most octaves of relief finer than its normal map a ground's pixels bend their normal by.</summary>
    public const int MostDetailOctaves = 4;

    /// <summary>How far apart the bumps of the broadest of the ground's finer relief are, in metres: the relief its normal
    /// map is too coarse to hold, which only bends its normal pixel by pixel - each octave three times finer than the one
    /// before, and gone where it is finer than the pixel.</summary>
    public float DetailWavelength { get; init; }

    /// <summary>How high the broadest bumps of the finer relief are, in metres; each octave a third as high as the one
    /// before, as steep.</summary>
    public float DetailHeight { get; init; }

    /// <summary>How many octaves of finer relief the pixels bend their normal by: none to
    /// <see cref="MostDetailOctaves"/>.</summary>
    public int DetailOctaves { get; init; }
}
