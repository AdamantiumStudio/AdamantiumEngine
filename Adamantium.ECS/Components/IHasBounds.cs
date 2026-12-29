using Adamantium.Mathematics;

namespace Adamantium.ECS.Components
{
    /// <summary>A component that knows how big its entity is before, or without, any mesh of it: a generated body.</summary>
    public interface IHasBounds : IComponent
    {
        Bounds Bounds { get; }

        bool IsSolid => true;
    }
}
