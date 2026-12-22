extern alias engine;
using Adamantium.ECS;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.ProceduralGeometry;
using Adamantium.ProceduralGeometry.Shapes;
using engine::Adamantium.Engine.EntityServices;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A scene processor that knows one entity for a box the physics takes it for, though it has no collider.</summary>
internal sealed class OutliningSceneProcessor(Entity known, Vector3F size, Vector3F color) : ForwardPlusRenderingProcessor
{
    private readonly Mesh lines = Shapes.Cube.GenerateGeometry(GeometryType.Outlined, size.X, size.Y, size.Z);

    protected override ColliderOutline? OutlineWithoutCollider(Entity entity) => ReferenceEquals(entity, known)
        ? new ColliderOutline(lines, entity.Transform.GetMetadata(ActiveCamera).WorldMatrixF, color)
        : null;
}
