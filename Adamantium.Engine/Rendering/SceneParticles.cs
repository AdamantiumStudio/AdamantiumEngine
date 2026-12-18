using System;
using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Particles;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>The particles of a scene's emitters, a system each: made as an emitter is first met among the visible
/// entities, let go once it is no longer met.</summary>
internal sealed class SceneParticles(IGraphicsDevice device) : IDisposable
{
    // A frame longer than this, after a pause or a stall, moves the particles by this much only.
    private const double LongestStep = 0.1;

    private readonly Dictionary<ParticleEmitter, EmitterParticles> systems = [];
    private readonly HashSet<ParticleEmitter> met = [];
    private readonly List<ParticleEmitter> gone = [];
    private TimeSpan steppedAt;
    private bool hasStepped;

    /// <summary>Steps every playing emitter of <paramref name="scene"/> to <paramref name="now"/>: outside a rendering
    /// pass.</summary>
    public void Step(Scene scene, TimeSpan now)
    {
        var deltaTime = hasStepped ? (float)Math.Clamp((now - steppedAt).TotalSeconds, 0, LongestStep) : 0f;
        steppedAt = now;
        hasStepped = true;
        // The scene's index lists the emitters themselves: the entity each stands on is its owner.
        foreach (var emitter in scene.Components.Of<ParticleEmitter>())
        {
            if (emitter.IsEnabled && emitter.Owner is { Visible: true } entity)
            {
                Meet(entity, emitter, deltaTime);
            }
        }

        LetGoOfTheGone();
    }

    /// <summary>Lets every system go, as when no scene is shown.</summary>
    public void LetGoOfAll()
    {
        foreach (var particles in systems.Values)
        {
            particles.System.Dispose();
        }

        systems.Clear();
        hasStepped = false;
    }

    /// <summary>Draws the particles met at the last step, as seen from <paramref name="camera"/>; gives how many
    /// draws it took.</summary>
    public int Draw(Matrix4x4F view, Matrix4x4F viewProjection, WorldPosition camera)
    {
        foreach (var particles in systems.Values)
        {
            var world = Matrix4x4.CreateTranslation<float>((particles.Anchor - camera).As<float>());
            particles.System.Draw(world, view, viewProjection);
        }

        return systems.Count;
    }

    public void Dispose() => LetGoOfAll();

    private void Meet(Entity entity, ParticleEmitter emitter, float deltaTime)
    {
        met.Add(emitter);
        if (!systems.TryGetValue(emitter, out var particles))
        {
            particles = new EmitterParticles(IParticleSystem.Create(device, emitter), entity.Transform.WorldPosition);
            systems.Add(emitter, particles);
        }

        if (emitter.IsPlaying)
        {
            particles.System.Step(deltaTime, entity.Transform.GetWorldMatrixF(particles.Anchor));
        }
    }

    private void LetGoOfTheGone()
    {
        foreach (var emitter in systems.Keys)
        {
            if (!met.Contains(emitter))
            {
                gone.Add(emitter);
            }
        }

        foreach (var emitter in gone)
        {
            systems[emitter].System.Dispose();
            systems.Remove(emitter);
        }

        gone.Clear();
        met.Clear();
    }
}
