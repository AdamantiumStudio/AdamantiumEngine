using System.Collections.Generic;
using Adamantium.ECS.Components;

namespace Adamantium.EngineTests;

/// <summary>Settings no scene can write: XML has no form for a dictionary.</summary>
public sealed class CargoSettings : ComponentSettings
{
    public Dictionary<string, int> Crates { get; set; } = [];
}
