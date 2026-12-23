using Adamantium.Engine.EntityServices;

namespace Adamantium.Engine.MetalTests;

/// <summary>Draws the scene as the engine does and notes the pass its last opaque mesh was drawn by.</summary>
public sealed class PassNotingProcessor : ForwardPlusRenderingProcessor
{
    public string LastOpaquePass { get; private set; } = "";

    protected override int DrawIntoScene()
    {
        LastOpaquePass = GraphicsDevice.CurrentEffectPass.Name;
        return 0;
    }
}
