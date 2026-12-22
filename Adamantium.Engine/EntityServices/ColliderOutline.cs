using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;

namespace Adamantium.Engine.EntityServices;

/// <summary>The lines of a shape the physics takes an entity for, as a view draws them.</summary>
/// <param name="Mesh">The lines, kept by whoever gives them: their buffers are made once for each mesh.</param>
/// <param name="World">Where they stand against the camera of the view.</param>
/// <param name="Color">The color they are drawn in.</param>
public readonly record struct ColliderOutline(Mesh Mesh, Matrix4x4F World, Vector3F Color);
