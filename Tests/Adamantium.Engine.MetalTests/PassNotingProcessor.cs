using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Rendering;

namespace Adamantium.Engine.MetalTests;

/// <summary>Draws the scene as the engine does and notes the pass its last opaque mesh was drawn by.</summary>
public sealed class PassNotingProcessor : ForwardPlusRenderingProcessor
{
    public string LastOpaquePass { get; private set; } = "";

    /// <summary>Whether directional lights cast their shadows by maps, for all that the device traces rays.</summary>
    public bool HasShadowMaps { get; set; }

    protected override LightShadows ShadowsOf(Light light) =>
        HasShadowMaps && light.IsWithShadows ? LightShadows.ByMaps : base.ShadowsOf(light);

    protected override int DrawIntoScene()
    {
        LastOpaquePass = GraphicsDevice.CurrentEffectPass.Name;
        return 0;
    }
}
