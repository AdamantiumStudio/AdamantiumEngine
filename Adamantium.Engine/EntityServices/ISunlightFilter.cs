using Adamantium.ECS;
using Adamantium.ECS.Components;

namespace Adamantium.Engine.EntityServices;

/// <summary>Something of a world's that says how its scenes' directional lights reach what they light - where the light
/// comes from, its color and strength. An entity service of the world is one, and every scene drawing of its world asks
/// each.</summary>
public interface ISunlightFilter
{
    /// <summary>What <paramref name="light"/>, a directional light of <paramref name="scene"/>, gives the scene seen
    /// through <paramref name="camera"/>: <paramref name="sunlight"/>, changed or as it
    /// is.</summary>
    Sunlight Reaching(Scene scene, Camera camera, Light light, Sunlight sunlight);
}
