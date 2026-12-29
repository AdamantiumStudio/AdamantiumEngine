namespace Adamantium.Engine.Rendering;

/// <summary>The meshlets of one frame, those of a see-through mesh too and every copy's its own.</summary>
/// <param name="Tested">Those the task shaders were given: of every mesh in view that mesh shaders draw.</param>
/// <param name="Drawn">Those of them the task shaders let through, as the graphics card counted them.</param>
public readonly record struct MeshletCounts(long Tested, long Drawn);
