using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;

namespace Adamantium.Engine.EntityServices;

/// <summary>Drawing over the whole of the target a device draws into: what draws over a frame drawn and the scene's own
/// drawing alike.</summary>
public static class OverTargetDrawing
{
    /// <summary>Draws one triangle over the whole target; the device's drawing state is as it was after.</summary>
    /// <param name="device">The device drawing into the target.</param>
    /// <param name="pass">What draws it.</param>
    /// <param name="blendEquation">How it is blended over what is there.</param>
    /// <param name="instances">How many of it, for a pass that sends each into a layer of its own.</param>
    /// <param name="givesDepth">Whether the pass gives a depth, tested and written as a mesh's is.</param>
    public static void DrawOverTarget(this IGraphicsDevice device, IEffectPass pass, BlendEquation blendEquation,
        uint instances = 1, bool givesDepth = false)
    {
        var blend = device.ColorBlendEquation;
        var vertexTypes = device.VertexTypes;
        var topology = device.PrimitiveTopology;
        var polygonMode = device.PolygonMode;
        var cullMode = device.CullMode;
        var depthTest = device.DepthTestEnabled;
        var depthWrite = device.DepthWriteEnable;
        device.ColorBlendEquation = blendEquation;
        device.VertexType = null;
        device.PrimitiveTopology = PrimitiveType.TriangleList;
        device.PolygonMode = FillMode.Solid;
        device.CullMode = CullMode.None;
        device.DepthTestEnabled = givesDepth;
        device.DepthWriteEnable = givesDepth;
        try
        {
            pass.Apply();
            device.Draw(3, instances);
        }
        finally
        {
            device.ColorBlendEquation = blend;
            device.SetVertexTypes(vertexTypes);
            device.PrimitiveTopology = topology;
            device.PolygonMode = polygonMode;
            device.CullMode = cullMode;
            device.DepthTestEnabled = depthTest;
            device.DepthWriteEnable = depthWrite;
        }
    }
}
