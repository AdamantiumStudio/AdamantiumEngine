extern alias engine;
using Adamantium.ECS;
using engine::Adamantium.Engine.Tools;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A selection outline that leaves out the entity of its name: what is under it is outlined all the same.</summary>
internal sealed class LeavingOneOut : SelectionOutline
{
    public const string Name = "Left out";

    protected override bool IsOutlined(Entity entity) => entity.Name != Name;
}
