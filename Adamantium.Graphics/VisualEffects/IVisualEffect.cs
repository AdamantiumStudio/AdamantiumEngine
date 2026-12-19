using System;

namespace Adamantium.Graphics.VisualEffects;

/// <summary>An effect drawn in a scene that lives on with time, as a fire or lightning does: stepped outside a rendering
/// pass, drawn inside one.</summary>
public interface IVisualEffect : IDisposable
{
    /// <summary>Moves it on by <paramref name="deltaTime"/> seconds.</summary>
    void Step(float deltaTime);

    /// <summary>Draws it inside a rendering pass, its light added to what is behind it, where <paramref name="world"/>
    /// places it with the eye at the origin; gives how many draws it took, none while there is nothing to see.</summary>
    int Draw(Matrix4x4F world, Matrix4x4F viewProjection);
}
