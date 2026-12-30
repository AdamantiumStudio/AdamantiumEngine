namespace Adamantium.Engine.EntityServices;

/// <summary>How fine the shadows are that a scene's brightest directional light casts by maps in a view, how far from
/// the eye they go and how often they are drawn anew: the higher, the longer a frame takes.</summary>
public enum ShadowQuality
{
    /// <summary>It casts none.</summary>
    Off,

    /// <summary>Coarse and near the eye alone.</summary>
    Low,

    /// <summary>As far as <see cref="High"/>, coarser.</summary>
    Medium,

    /// <summary>Fine near the eye, and as far as the ground is told apart.</summary>
    High,

    /// <summary>The finest, drawn anew the most often.</summary>
    Highest
}
