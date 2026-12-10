using System.Collections.Generic;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;

namespace Adamantium.Engine.EntityServices;

/// <summary>Something of a world's that says how its scenes' directional lights reach what they light: a star, whose
/// light comes from where it stands, and a planet's air, which dims a sun and reddens it low in the sky. An entity
/// service of the world is one, and every scene drawing of its world asks each.</summary>
public interface ISunlightFilter
{
    /// <summary>What <paramref name="light"/>, a directional light of <paramref name="scene"/>, gives the scene seen
    /// through <paramref name="camera"/> before any air: <paramref name="sunlight"/>, changed or as it is.</summary>
    Sunlight Reaching(Scene scene, Camera camera, Light light, Sunlight sunlight);

    /// <summary>Adds to <paramref name="airs"/> the air the sunlight of <paramref name="scene"/> goes through, seen
    /// through <paramref name="camera"/>, its tables on <paramref name="device"/>.</summary>
    void CollectAirs(IGraphicsDevice device, Scene scene, Camera camera, List<SunlightAir> airs);
}
