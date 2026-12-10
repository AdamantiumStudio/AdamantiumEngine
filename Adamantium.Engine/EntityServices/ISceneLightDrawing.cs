using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;

namespace Adamantium.Engine.EntityServices;

/// <summary>Something drawn into a scene's light - the high-range target a <see cref="ForwardPlusRenderingProcessor"/>
/// lights its scene in - after the scene's opaque surfaces and before its see-through ones, ahead of the tone mapping:
/// so drawn as bright as the scene, tested against its depth, and seen through what is see-through over it. An entity
/// service of the world that draws something its own way - a generated thing's surface - is one, and every scene drawing
/// of its world draws it, the editor's and a game's alike.</summary>
public interface ISceneLightDrawing
{
    /// <summary>Readies on <paramref name="device"/>, before the scene's drawing of the frame begins, what it draws of
    /// <paramref name="scene"/> through <paramref name="camera"/> - textures written, mip levels made - outside
    /// rendering, as a drawing cannot. Every drawing of the scene in the frame calls it with its own camera; once a frame
    /// is enough for most. An environment capture's face is drawn through a camera nothing was readied for.</summary>
    void PrepareSceneLight(IGraphicsDevice device, Camera camera, Scene scene);

    /// <summary>Draws into the target bound on <paramref name="device"/>, through <paramref name="camera"/>, what it
    /// draws of <paramref name="scene"/>; gives how many draw calls it made. <paramref name="sceneDepth"/> is the depth
    /// the scene's opaque surfaces left, one sample a pixel of the target, for its shaders to read - null where there
    /// is none to read. The device's state is its own to set, and the scene's drawing sets what it needs again after.
    /// </summary>
    int DrawInSceneLight(IGraphicsDevice device, Camera camera, Scene scene, ITexture sceneDepth);

    /// <summary>Lets go of what it holds on <paramref name="device"/>: the scene's drawing on it is over - its window
    /// closed, or its output moved to another device. What frames in flight may still read is let go once they are
    /// done (<see cref="IGraphicsDevice.AddToDeferDisposeQueue"/>); drawn on it again, it makes it anew.</summary>
    void ReleaseDevice(IGraphicsDevice device);
}
