using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;

namespace Adamantium.Engine.EntityServices;

/// <summary>Something of a world's that stands between its scenes' directional lights and what they light - a planet's
/// air, which dims a sun and reddens it low in the sky. An entity service of the world is one, and every scene drawing of
/// its world lights the scene by each directional light's colour times what every such service lets through to the
/// camera it draws through.</summary>
public interface ISunlightFilter
{
    /// <summary>How much of <paramref name="light"/>, a directional light of <paramref name="scene"/>, reaches
    /// <paramref name="camera"/>: a share of its red, green and blue, each from nought to one - one, all of it, where
    /// nothing of the service's stands in the way.</summary>
    Vector3F LightReaching(Scene scene, Camera camera, Light light);
}
