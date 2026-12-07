using System;
using System.Collections.Generic;
using Adamantium.Core;

namespace Adamantium.ECS;

/// <summary>The sections of a game project's settings a world's game was started with (<see cref="LaunchSection"/>),
/// by name: each part of the game takes its own (<see cref="TryGet"/>) and reads it as it wrote it. A world holds them
/// in its satellites (<see cref="Of"/>); what starts a game sets them before it starts (<see cref="Set"/>).</summary>
public sealed class LaunchSections
{
    private readonly Dictionary<string, byte[]> sections = new(StringComparer.Ordinal);

    /// <summary>Takes <paramref name="launched"/> in place of the sections held - the last of two of one name.</summary>
    public void Set(IEnumerable<LaunchSection> launched)
    {
        ArgumentNullException.ThrowIfNull(launched);
        sections.Clear();
        foreach (var section in launched)
        {
            if (section?.Name is { } name && section.Data is { } data)
                sections[name] = data;
        }
    }

    /// <summary>The section named <paramref name="name"/>, when the game was started with one.</summary>
    public bool TryGet(string name, out byte[] data)
    {
        ArgumentNullException.ThrowIfNull(name);
        return sections.TryGetValue(name, out data);
    }

    /// <summary>The sections <paramref name="world"/>'s game was started with - none until they are set.</summary>
    public static LaunchSections Of(EntityWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Satellites.GetOrAdd(() => new LaunchSections());
    }
}
