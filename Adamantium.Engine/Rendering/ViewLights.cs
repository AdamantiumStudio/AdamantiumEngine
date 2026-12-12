using Adamantium.Mathematics;

namespace Adamantium.Engine.Rendering;

/// <summary>The lights of a view as the engine's shaders read them (<c>Includes/ClusteredLights.fxh</c>): every light of
/// its scene on the card, the directional ones first, and for each of the view's clusters - a tile of the screen over a
/// range of depths - the point and spot lights that reach it. Good while the view it was made for is drawn.</summary>
/// <param name="Lights">The address of the lights (<see cref="ClusterLight"/>).</param>
/// <param name="Count">How many lights there are, directional ones included.</param>
/// <param name="DirectionalCount">How many of them, first, are directional.</param>
/// <param name="ClusterCounts">The address of how many lights each cluster has.</param>
/// <param name="ClusterLights">The address of each cluster's lights, as their places among
/// <paramref name="Lights"/>.</param>
/// <param name="ClusterDepth">x the clusters' near, y their far, z slices per unit of log depth, w log(near).</param>
/// <param name="InverseScale">The inverse of the projection's x and y scales.</param>
/// <param name="ClusterW">The projection's w at a depth, as depth * x + y.</param>
/// <param name="ViewportRect">The viewport in the target's pixels: x, y, width, height.</param>
public readonly record struct ViewLights(
    ulong Lights,
    uint Count,
    uint DirectionalCount,
    ulong ClusterCounts,
    ulong ClusterLights,
    Vector4F ClusterDepth,
    Vector2F InverseScale,
    Vector2F ClusterW,
    Vector4F ViewportRect);
