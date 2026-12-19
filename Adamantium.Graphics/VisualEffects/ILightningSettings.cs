namespace Adamantium.Graphics.VisualEffects;

/// <summary>What lightning looks like: a jagged, branching channel between its entity and a point away from it, struck
/// again and again, each strike a new channel.</summary>
public interface ILightningSettings
{
    /// <summary>In meters, in its entity's frame: where the bolt strikes, its entity being where it starts.</summary>
    Vector3F Target { get; }

    /// <summary>In meters: how thick the main channel is; its branches are thinner.</summary>
    float Thickness { get; }

    /// <summary>How bright its light is: above one, a high dynamic range scene makes it glow.</summary>
    float Brightness { get; }

    /// <summary>The color of its glow; its core is white hot.</summary>
    Vector3F Color { get; }

    /// <summary>How far the channel strays from a straight line at each of its turns, a part of each piece's length.
    /// </summary>
    float Jaggedness { get; }

    /// <summary>How much it branches, from 0 none to 1 many.</summary>
    float Branching { get; }

    /// <summary>How wide the glow about the channel reaches, a multiple of its thickness.</summary>
    float Glow { get; }

    /// <summary>In seconds: how long between strikes, on average.</summary>
    float Interval { get; }

    /// <summary>How many return strokes flash down the channel each strike, the later ones weaker.</summary>
    int Strokes { get; }

    /// <summary>Picks the channels and the rhythm: two bolts with different seeds strike differently.</summary>
    uint Seed { get; }
}
