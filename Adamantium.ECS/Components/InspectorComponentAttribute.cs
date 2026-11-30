using System;

namespace Adamantium.ECS.Components;

/// <summary>Marks a component type the editor's inspector shows and offers to add to an entity, in its
/// <see cref="Group"/> and with its <see cref="Icon"/>. An engine type without it is not offered: a transform, a
/// placeholder, the component that makes an entity a light or a shape. The game's components are offered all the same;
/// it gives them a group and an icon of their own. Not inherited: each type is marked itself.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class InspectorComponentAttribute : Attribute
{
    /// <summary>A game's component that names only its <see cref="Icon"/>: it is listed under its namespace. An engine
    /// type names its group.</summary>
    public InspectorComponentAttribute()
    {
    }

    public InspectorComponentAttribute(string group)
    {
        Group = group;
    }

    /// <summary>The group the inspector lists it in: one of <see cref="ComponentGroups"/>, or a name of the game's own;
    /// null for a game's component listed under its namespace.</summary>
    public string Group { get; }

    /// <summary>The key of the editor's icon for it. A game's component names one of <see cref="GameIcons"/> or of the
    /// game's own icons - the file of icons its code project names - drawn in its namespace's color; any other key, or
    /// none, is <see cref="GameIcons.Code"/>. An engine component names its own picture, null for the editor's icon of a
    /// component.</summary>
    public string Icon { get; set; }
}
