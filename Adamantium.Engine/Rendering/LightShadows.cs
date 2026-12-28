namespace Adamantium.Engine.Rendering;

/// <summary>How a light casts its shadows in a frame.</summary>
public enum LightShadows
{
    /// <summary>It casts none.</summary>
    None,

    /// <summary>By rays, where the device traces them.</summary>
    ByRays,

    /// <summary>By maps drawn from the light, a directional one's alone, on any device: the brightest light's of those.
    /// In a view drawn by rays, by rays.</summary>
    ByMaps
}
