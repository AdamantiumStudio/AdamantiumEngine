using System.Collections.Generic;

namespace Adamantium.Engine.Rendering;

/// <summary>The copies of a mesh one instanced call draws in a frame, and where they start in the frame's instance
/// buffer.</summary>
public sealed class MeshDrawGroup
{
    /// <summary>What the copies share.</summary>
    public MeshDrawKey Key { get; set; }

    /// <summary>The copies, in the order they were met.</summary>
    public List<MeshInstance> Instances { get; } = [];

    /// <summary>Where the first copy is in the frame's instance buffer.</summary>
    public uint First { get; set; }
}
