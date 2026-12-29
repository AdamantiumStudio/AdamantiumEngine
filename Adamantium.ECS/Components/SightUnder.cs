using Adamantium.Mathematics;

namespace Adamantium.ECS.Components;

internal readonly record struct SightUnder(WorldPosition Level, Vector3<double> Up, double Distance)
{
    public double HeightOf(WorldPosition eye) => Vector3<double>.Dot(eye - Level, Up);
}
