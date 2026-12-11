using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;

namespace Adamantium.Engine.EntityServices;

/// <summary>A module's own shaders for a world's scenes: an effect built on the engine's
/// (<c>Includes/ForwardPlus.fxh</c>) that adds techniques for what the module draws
/// (<see cref="MaterialShading"/>), or changes how light reaches every surface. An entity service of the world is one;
/// the first of the world's draws its scenes, and without one the engine's own effect does.</summary>
public interface ISceneShading
{
    /// <summary>The effect, compiled; it has every technique and pass of the engine's.</summary>
    EffectData Effect { get; }

    /// <summary>Gives <paramref name="effect"/> - <see cref="Effect"/> made on <paramref name="device"/> - the values of
    /// the module's own parameters for a view of <paramref name="scene"/> through <paramref name="camera"/>. Asked for
    /// each view before it is drawn.</summary>
    void SetParameters(Effect effect, IGraphicsDevice device, Scene scene, Camera camera);
}
