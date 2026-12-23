namespace Adamantium.Engine.EntityServices;

/// <summary>How a whole view draws meshes.</summary>
public enum ViewDisplay
{
    Shaded,
    Wireframe,
    ShadedWireframe,

    /// <summary>What mesh shaders draw, each meshlet in a color of its own and whole, with no texture to cut it out;
    /// the rest shaded as it is.</summary>
    Meshlets,

    /// <summary>By rays, clearer with every frame nothing moves in; skinned meshes, and all of it on a device without
    /// rays, shaded.</summary>
    RayTraced,
}
