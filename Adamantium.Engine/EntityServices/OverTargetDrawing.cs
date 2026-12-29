using System;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;

namespace Adamantium.Engine.EntityServices;

/// <summary>Drawing over the whole of the target a device draws into: what draws over a frame drawn and the scene's own
/// drawing alike.</summary>
public static class OverTargetDrawing
{
    /// <summary>Draws <paramref name="pass"/> over the whole of <paramref name="targets"/>, all of one size, in place
    /// of what they hold.</summary>
    internal static void DrawInto(this IGraphicsDevice device, ReadOnlySpan<IRenderTarget> targets, IEffectPass pass)
    {
        var channels = device.ColorComponentFlags;
        device.BeginRendering(new RenderingDescription { Colors = targets, ColorLoad = LoadAction.DontCare });
        try
        {
            var (width, height) = (targets[0].Width, targets[0].Height);
            device.ColorComponentFlags = ColorWriteMask.All;
            device.SetViewports(new Viewport<float>(0, 0, width, height, 0, 1));
            device.SetScissors(new Rectangle<int>(0, 0, (int)width, (int)height));
            device.DrawOverTarget(pass, ColorBlendEquations.Opaque);
        }
        finally
        {
            device.ColorComponentFlags = channels;
            device.EndRendering();
        }
    }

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
