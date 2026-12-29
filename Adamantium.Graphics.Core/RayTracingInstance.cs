using Adamantium.Mathematics;

namespace Adamantium.Graphics.Core;

/// <summary>A copy of a mesh in a <see cref="RayTracingScene"/>. A shader is told of it as InstanceID: its place in the
/// list the scene was built of.</summary>
/// <param name="Geometry">The mesh's triangles.</param>
/// <param name="World">Where the copy stands.</param>
/// <param name="IsOpaque">Whether every triangle a ray meets stops it; otherwise the shader decides for each.</param>
public readonly record struct RayTracingInstance(RayTracingGeometry Geometry, Matrix4x4F World, bool IsOpaque = true);
