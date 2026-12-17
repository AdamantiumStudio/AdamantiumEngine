namespace Adamantium.Engine.Scenes;

/// <summary>A field's value of a <see cref="SceneComponent"/>, as the scene file writes it: an attribute, or - for a
/// field that holds settings, <paramref name="IsXml"/> - an element, its XML the text.</summary>
public readonly record struct SceneValue(string Name, string Text, bool IsXml = false);
