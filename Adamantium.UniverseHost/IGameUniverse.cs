using Adamantium.ECS.Components;
using Adamantium.Engine.Scenes;
using Adamantium.Multiverse;

namespace Adamantium.UniverseHost;

/// <summary>A universe a game plays in (<see cref="GamePlayer"/>): shown through a camera of the game's scene, and drawn
/// with what the game's code brings.</summary>
public interface IGameUniverse : IUniverse
{
    /// <summary>Shows the game through <paramref name="camera"/>, a camera of its scene, now or once the output comes.
    /// On the universe's thread.</summary>
    void LookThrough(Camera camera);

    /// <summary>Shows the game from where the viewer looked, <paramref name="view"/>, through the output's own camera -
    /// for a scene with no camera; now or once the output comes. On the universe's thread.</summary>
    void LookFrom(CameraView view);

    /// <summary>Whether <paramref name="camera"/> is the output's own, not one of the scene's.</summary>
    bool IsOwnCamera(Camera camera);

    /// <summary>Attaches to the output's rendering the processors the game's code given now names, and the code it
    /// refers to. On the universe's thread, once the code is given.</summary>
    void AttachSceneRenderingProcessors();
}
