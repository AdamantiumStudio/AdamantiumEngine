using System;
using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.VisualEffects;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>The volumetric fires and lightning of a scene, an effect each: made as its component is first met among the
/// visible entities, let go once it is no longer met.</summary>
internal sealed class SceneVisualEffects(IGraphicsDevice device) : IDisposable
{
    // A frame longer than this, after a pause or a stall, moves the effects on by this much only.
    private const double LongestStep = 0.1;

    private readonly Dictionary<Component, PlacedVisualEffect> effects = [];
    private readonly HashSet<Component> met = [];
    private readonly List<Component> gone = [];
    private TimeSpan steppedAt;
    private bool hasStepped;

    /// <summary>Steps every playing effect of <paramref name="scene"/> to <paramref name="now"/>: outside a rendering
    /// pass.</summary>
    public void Step(Scene scene, TimeSpan now)
    {
        var deltaTime = hasStepped ? (float)Math.Clamp((now - steppedAt).TotalSeconds, 0, LongestStep) : 0f;
        steppedAt = now;
        hasStepped = true;
        foreach (var fire in scene.Components.Of<VolumetricFire>())
        {
            if (fire.IsEnabled && fire.Owner is { Visible: true } entity)
            {
                Meet(entity, fire, () => IVolumetricFire.Create(device, fire), fire.IsPlaying ? deltaTime : 0f);
            }
        }

        foreach (var lightning in scene.Components.Of<Lightning>())
        {
            if (lightning.IsEnabled && lightning.Owner is { Visible: true } entity)
            {
                Meet(entity, lightning, () => ILightning.Create(device, lightning), lightning.IsPlaying ? deltaTime : 0f);
            }
        }

        LetGoOfTheGone();
    }

    /// <summary>Lets every effect go, as when no scene is shown.</summary>
    public void LetGoOfAll()
    {
        foreach (var placed in effects.Values)
        {
            placed.Effect.Dispose();
        }

        effects.Clear();
        hasStepped = false;
    }

    /// <summary>Draws the effects met at the last step, as seen from <paramref name="camera"/>; gives how many draws it
    /// took.</summary>
    public int Draw(Matrix4x4F viewProjection, WorldPosition camera)
    {
        var draws = 0;
        foreach (var placed in effects.Values)
        {
            var world = placed.Place * Matrix4x4.CreateTranslation<float>((placed.Anchor - camera).As<float>());
            draws += placed.Effect.Draw(world, viewProjection);
        }

        return draws;
    }

    public void Dispose() => LetGoOfAll();

    private void Meet(Entity entity, Component component, Func<IVisualEffect> create, float deltaTime)
    {
        met.Add(component);
        if (!effects.TryGetValue(component, out var placed))
        {
            placed = new PlacedVisualEffect(create(), entity.Transform.WorldPosition);
            effects.Add(component, placed);
        }

        placed.Place = entity.Transform.GetWorldMatrixF(placed.Anchor);
        placed.Effect.Step(deltaTime);
    }

    private void LetGoOfTheGone()
    {
        foreach (var component in effects.Keys)
        {
            if (!met.Contains(component))
            {
                gone.Add(component);
            }
        }

        foreach (var component in gone)
        {
            effects[component].Effect.Dispose();
            effects.Remove(component);
        }

        gone.Clear();
        met.Clear();
    }
}
