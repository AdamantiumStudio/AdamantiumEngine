using System;

namespace Adamantium.Graphics.VisualEffects;

/// <summary>An effect drawn in a scene that lives on with time, as a fire or lightning does: stepped outside a rendering
/// pass, drawn inside one.</summary>
public interface IVisualEffect : IDisposable
{
    /// <summary>Moves it on by <paramref name="deltaTime"/> seconds.</summary>
    void Step(float deltaTime);

    /// <summary>Draws it inside a rendering pass, depth tested, not written, its light added to what is behind it;
    /// <paramref name="world"/> places it within the view's world, where the eye stands at the origin.</summary>
    void Draw(Matrix4x4F world, Matrix4x4F view, Matrix4x4F viewProjection);
}
