using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.VisualEffects;

/// <summary>A fire drawn as a volume of noise, marched through by each pixel's ray: real depth from every side.</summary>
public interface IVolumetricFire : IVisualEffect
{
    /// <summary>The settings it reads every draw.</summary>
    IVolumetricFireSettings Settings { get; set; }

    /// <summary>A fire drawing on <paramref name="device"/>, as <paramref name="settings"/> say.</summary>
    static IVolumetricFire Create(IGraphicsDevice device, IVolumetricFireSettings settings) =>
        new MarchedFire(device, settings);
}
