using System;
using System.Xml.Serialization;

namespace Adamantium.ECS;

/// <summary>A game project's graphics, a section of its settings (<see cref="ProjectSettings.Graphics"/>): what its
/// drawing does beyond the scene - water drops on the camera's lens. A world holds the project's graphics in its
/// satellites (<see cref="Of"/>); what makes the drops - water a camera comes up out of, rain - asks it first.</summary>
public sealed class ProjectGraphics
{
    /// <summary>Whether a camera coming up out of water has drops on its lens, running down and drying.</summary>
    [XmlAttribute]
    public bool LensDropsAfterSurfacing { get; set; } = true;

    /// <summary>Whether rain falling on a camera leaves drops on its lens.</summary>
    [XmlAttribute]
    public bool LensDropsInRain { get; set; } = true;

    /// <summary>Takes every setting of <paramref name="other"/>: the world's own keeps the instance its users hold.
    /// </summary>
    public void CopyFrom(ProjectGraphics other)
    {
        ArgumentNullException.ThrowIfNull(other);
        LensDropsAfterSurfacing = other.LensDropsAfterSurfacing;
        LensDropsInRain = other.LensDropsInRain;
    }

    /// <summary>The project's graphics <paramref name="world"/> is drawn with, made with the defaults the first time it
    /// is asked for: a game or an editor sets it from the project (<see cref="CopyFrom"/>).</summary>
    public static ProjectGraphics Of(EntityWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Satellites.GetOrAdd(() => new ProjectGraphics());
    }
}
