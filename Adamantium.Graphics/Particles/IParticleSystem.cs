using System;
using Adamantium.Graphics.Core;

namespace Adamantium.Graphics.Particles;

/// <summary>Particles of one emitter living on the card: stepped outside a rendering pass, drawn inside one.</summary>
public interface IParticleSystem : IDisposable
{
    /// <summary>The settings it reads every step; replaced whole by one whose settings are copies taken as they change.
    /// </summary>
    IParticleSettings Settings { get; set; }

    /// <summary>Emits and moves its particles by <paramref name="deltaTime"/> seconds, the emitter at
    /// <paramref name="emitter"/>: recorded into the frame before its rendering pass begins.</summary>
    void Step(float deltaTime, Matrix4x4F emitter);

    /// <summary>Draws its living particles inside a rendering pass, facing the camera, depth tested, not written;
    /// <paramref name="world"/> places the frame its emitters were given in within the view's world.</summary>
    void Draw(Matrix4x4F world, Matrix4x4F view, Matrix4x4F viewProjection);

    /// <summary>Whether none can be living: nothing emitted for longer than the longest life, no rate, no burst
    /// asked for. Whoever steps it only for its particles can stop then.</summary>
    bool IsQuiet { get; }

    /// <summary>Emits <paramref name="count"/> particles at once on the next step, on top of the rate.</summary>
    void Burst(int count);

    /// <summary>Kills every particle: the next step starts from none.</summary>
    void Restart();

    /// <summary>A system drawing on <paramref name="device"/>, as <paramref name="settings"/> say.</summary>
    static IParticleSystem Create(IGraphicsDevice device, IParticleSettings settings) =>
        new ParticleSystem(device, settings);
}
