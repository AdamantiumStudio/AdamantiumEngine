using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Vulkan.Core;

namespace Adamantium.Engine.EntityServices;

/// <summary>Drawing over the whole of the target a device draws into: what draws over a frame drawn
/// (<see cref="IOverFrameDrawing"/>) and the scene's own drawing alike.</summary>
public static class OverTargetDrawing
{
    /// <summary>One triangle over the whole target drawn into by <paramref name="pass"/>, blended so, neither tested
    /// against depth nor writing it; <paramref name="instances"/> of it for a pass that sends each into a layer of its
    /// own. The device's drawing state is as it was after.</summary>
    public static void DrawOverTarget(this IGraphicsDevice device, IEffectPass pass, ColorBlendEquationEXT blendEquation,
        uint instances = 1)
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
        device.PrimitiveTopology = PrimitiveTopology.TriangleList;
        device.PolygonMode = PolygonMode.Fill;
        device.CullMode = CullModeFlagBits.None;
        device.DepthTestEnabled = false;
        device.DepthWriteEnable = false;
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
