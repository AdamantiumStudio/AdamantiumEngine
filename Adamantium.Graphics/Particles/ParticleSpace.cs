namespace Adamantium.Graphics.Particles;

/// <summary>What particles move in once emitted.</summary>
public enum ParticleSpace
{
    /// <summary>In the world: the emitter moving away leaves them where they are, a trail behind it.</summary>
    World,

    /// <summary>With the emitter: they keep their place to it as it moves and turns.</summary>
    Emitter
}
