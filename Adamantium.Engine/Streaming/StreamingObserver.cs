using Adamantium.Mathematics;

namespace Adamantium.Engine.Streaming;

/// <summary>Something the world is streamed around - a camera, a player's vehicle: the cells near it are made fine, the
/// far ones coarse. <see cref="Position"/> is in the partition's own space.</summary>
public readonly record struct StreamingObserver(Vector3<double> Position);
