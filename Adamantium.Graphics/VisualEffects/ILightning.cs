using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.VisualEffects;

/// <summary>Lightning striking again and again: each strike a new channel, its leader growing down it, then its return
/// strokes flashing.</summary>
public interface ILightning : IVisualEffect
{
    /// <summary>The settings it reads every step and draw.</summary>
    ILightningSettings Settings { get; set; }

    /// <summary>Strikes at once on the next step, with a new channel, whatever the interval says.</summary>
    void Strike();

    /// <summary>Lightning drawing on <paramref name="device"/>, as <paramref name="settings"/> say.</summary>
    static ILightning Create(IGraphicsDevice device, ILightningSettings settings) => new StruckLightning(device, settings);
}
