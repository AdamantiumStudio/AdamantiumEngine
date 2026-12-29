namespace Adamantium.Graphics.VisualEffects;

/// <summary>What a volumetric fire looks like: a box of rising, warped noise cut to a fire's shape and lit by its heat.
/// </summary>
public interface IVolumetricFireSettings
{
    /// <summary>In meters: the box the fire burns in, its base at the box's bottom.</summary>
    Vector3F Size { get; }

    /// <summary>How bright its light is: above one, a high dynamic range scene makes it glow.</summary>
    float Brightness { get; }

    /// <summary>In meters a second: how fast the flame rises.</summary>
    float RiseSpeed { get; }

    /// <summary>How many of the noise's cells there are a meter: more, the smaller its tongues.</summary>
    float NoiseScale { get; }

    /// <summary>How many layers of noise, each finer than the last, from 1 to 8: more, the more ragged its edges.</summary>
    int Detail { get; }

    /// <summary>How much the flame is warped by noise of its own, curling and licking as it rises: 0 none.</summary>
    float Turbulence { get; }

    /// <summary>Picks the noise: two fires with different seeds burn differently.</summary>
    uint Seed { get; }
}
