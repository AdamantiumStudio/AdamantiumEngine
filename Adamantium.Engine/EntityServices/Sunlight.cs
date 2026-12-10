using Adamantium.Mathematics;

namespace Adamantium.Engine.EntityServices;

/// <summary>What a directional light gives a scene seen through one camera: the way its light travels, a unit direction
/// in the world, and its colour times its strength.</summary>
public readonly record struct Sunlight(Vector3F Direction, Vector3F Color);
