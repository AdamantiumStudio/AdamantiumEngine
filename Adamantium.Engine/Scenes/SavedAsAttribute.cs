using System;

namespace Adamantium.Engine.Scenes;

/// <summary>A name a component's property had before: what a scene written then calls its value. The property takes the
/// value where the component has no property of that name now; one property taken apart into several - each marked with
/// the name it had - gives each of them its value.</summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = true)]
public sealed class SavedAsAttribute : Attribute
{
    public SavedAsAttribute(string name)
    {
        Name = name;
    }

    /// <summary>The name the property had.</summary>
    public string Name { get; }
}
