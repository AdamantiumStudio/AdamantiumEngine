using Adamantium.ECS;

namespace Adamantium.Engine.EntityServices;

/// <summary>What of the reflections a scene asks for (<see cref="SceneEnvironment.HasTracedReflections"/>) rays find
/// for a view; all other surfaces mirror the environment map alone.</summary>
public enum ReflectionLevel
{
    /// <summary>None.</summary>
    Off,

    /// <summary>Those of smooth surfaces.</summary>
    Sharp,

    /// <summary>Those of rough surfaces too, blurred as far as they are rough.</summary>
    SharpAndBlurred,
}
