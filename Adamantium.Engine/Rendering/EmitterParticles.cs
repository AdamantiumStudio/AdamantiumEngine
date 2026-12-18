using Adamantium.Graphics.Particles;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>An emitter's particle system, and the point of the world its particles are reckoned from, so they keep
/// their precision far from the world's origin.</summary>
internal sealed class EmitterParticles(IParticleSystem system, WorldPosition anchor)
{
    public IParticleSystem System { get; } = system;

    public WorldPosition Anchor { get; } = anchor;
}
