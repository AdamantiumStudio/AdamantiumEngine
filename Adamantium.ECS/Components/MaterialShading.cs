using Adamantium.Graphics.Core;

namespace Adamantium.ECS.Components;

/// <summary>How a surface is shaded by a technique of its own in place of its lighting model's
/// (<see cref="Material.Shading"/>): one of the effect a world's module draws its scenes with. What the technique reads
/// of each copy it draws stays with the module; the engine only hands the copy its address.</summary>
public abstract class MaterialShading
{
    /// <summary>The technique, with passes named as the physical model's - <c>Opaque</c>, <c>Masked</c>,
    /// <c>Weighted</c>, and each <c>Skinned</c>. A pass it has not, or a scene drawn by an effect without it, is the
    /// lighting model's own.</summary>
    public abstract string Technique { get; }

    /// <summary>Puts what the technique reads of <paramref name="entity"/>'s copy where the frame drawn on
    /// <paramref name="device"/> reads it (<see cref="IGraphicsDevice.UploadFrameData{T}"/>), and gives its address -
    /// the shaders' <c>MeshInstance.data</c>; nought for nothing.</summary>
    public abstract ulong Upload(IGraphicsDevice device, Entity entity);
}
