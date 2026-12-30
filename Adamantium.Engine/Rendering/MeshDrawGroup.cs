using System.Collections.Generic;
using Adamantium.ECS;

namespace Adamantium.Engine.Rendering;

/// <summary>The copies of a mesh one instanced call draws in a frame, and where they start in the frame's instance
/// buffer.</summary>
public sealed class MeshDrawGroup
{
    /// <summary>What the copies share.</summary>
    public MeshDrawKey Key { get; set; }

    /// <summary>The copies, in the order they were met.</summary>
    public List<MeshInstance> Instances { get; } = [];

    /// <summary>The entity of each copy, in the same order.</summary>
    public List<Entity> Owners { get; } = [];

    /// <summary>Where the first copy is in the frame's instance buffer.</summary>
    public uint First { get; set; }

    /// <summary>The square of how far the nearest copy's origin is from the eye: opaque groups are drawn nearest first,
    /// so what they hide is never shaded.</summary>
    public float NearestSquared { get; set; } = float.MaxValue;

    /// <summary>How many groups of its kind the frame had met before it: groups as near are drawn in the order they were
    /// met, every frame alike.</summary>
    public int Met { get; set; }
}
