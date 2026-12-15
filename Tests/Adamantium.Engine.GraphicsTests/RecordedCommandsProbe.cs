using System;
using System.IO;
using System.Runtime.InteropServices;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A probe, not a test: draws a flat quad before and after a recording in several ways, one frame each, and
/// prints the pixels, to find which step loses the draw after the recording on a given GPU.</summary>
[TestFixture]
[Explicit("A probe for one GPU's behaviour; prints, asserts nothing.")]
public class RecordedCommandsProbe
{
    private const int Size = 100;
    private const int FloatsPerInstance = 20;

    private static readonly Vector3F[] Corners =
        [new(-1, -1, 0), new(1, -1, 0), new(-1, 1, 0), new(-1, 1, 0), new(1, -1, 0), new(1, 1, 0)];

    private static readonly Vector4F Red = new(1, 0, 0, 1);
    private static readonly Vector4F Green = new(0, 1, 0, 1);
    private static readonly Vector4F Blue = new(0, 0, 1, 1);

    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    [Test]
    public void PrintWhatEachWayDraws()
    {
        var device = (GraphicsDevice)GpuFixture.CreateRenderDevice();
        Assume.That(device.SupportsRecordedCommands, "the device cannot record secondary command buffers");

        using var effect = Effect.CompileFromFile(Path.Combine("EffectsData", "BasicEffect.fx"), device);
        effect.Parameters["viewProjection"].SetValue(Matrix4x4F.Identity);
        effect.Parameters["view"].SetValue(Matrix4x4F.Identity);
        effect.Parameters["JointCount"].SetValue(0u);

        using var vertices = Adamantium.Graphics.Buffer.Vertex.New(device, Quad());
        var presentation = new PresentationParameters(PresenterType.RenderTarget, Size, Size, IntPtr.Zero);
        using var presenter = GraphicsPresenter.Create(device, presentation, "recorded_commands_probe");
        var target = (Texture)presenter.RenderTarget.ResolveTexture;

        TestContext.Out.WriteLine("pixels: before (75,25) | after (75,75) | inside the recording (25,50)");

        Frame(device, presenter, target, effect, vertices, "no recording", _ => { });
        Frame(device, presenter, target, effect, vertices, "a second draw, no recording", d => Draw(d, effect, vertices, -0.5f, 0, Blue, "FlatInstanced", flat: true));
        Frame(device, presenter, target, effect, vertices, "an empty recording executed", d =>
        {
            var recording = d.BeginRecording(null);
            d.EndRecording();
            d.ExecuteRecorded(recording);
            recording.Dispose();
        });
        Frame(device, presenter, target, effect, vertices, "vertex and fragment unbound, no recording", d =>
            Unbind(d, [ShaderStageFlagBits.VertexBit, ShaderStageFlagBits.FragmentBit]));
        if (device.MainDevice.IsTessellationEnabled)
        {
            Frame(device, presenter, target, effect, vertices, "tessellation stages unbound, no recording", d =>
                Unbind(d, [ShaderStageFlagBits.TessellationControlBit, ShaderStageFlagBits.TessellationEvaluationBit]));
            Frame(device, presenter, target, effect, vertices, "all four unbound, no recording", d =>
                Unbind(d, [ShaderStageFlagBits.VertexBit, ShaderStageFlagBits.FragmentBit,
                    ShaderStageFlagBits.TessellationControlBit, ShaderStageFlagBits.TessellationEvaluationBit]));
        }

        // An empty recording executed, then one state set to another value: the engine sets the real one after, so a
        // driver that drops a set equal to what it had before the execute gets a change it cannot drop.
        Frame(device, presenter, target, effect, vertices, "empty, topology flipped", d =>
            AfterEmpty(d, c => c.SetPrimitiveTopology(PrimitiveTopology.PointList)));
        Frame(device, presenter, target, effect, vertices, "empty, cull flipped", d =>
            AfterEmpty(d, c => c.SetCullMode(CullModeFlagBits.FrontAndBack)));
        Frame(device, presenter, target, effect, vertices, "empty, front face flipped", d =>
            AfterEmpty(d, c => c.SetFrontFace(d.FrontFace == FrontFace.Clockwise ? FrontFace.CounterClockwise : FrontFace.Clockwise)));
        Frame(device, presenter, target, effect, vertices, "empty, polygon mode flipped", d =>
            AfterEmpty(d, c => c.SetPolygonModeEXT(PolygonMode.Point)));
        Frame(device, presenter, target, effect, vertices, "empty, rasterizer discard flipped", d =>
            AfterEmpty(d, c => c.SetRasterizerDiscardEnable(true)));
        Frame(device, presenter, target, effect, vertices, "empty, depth test and write flipped", d =>
            AfterEmpty(d, c =>
            {
                c.SetDepthTestEnable(false);
                c.SetDepthWriteEnable(false);
            }));
        Frame(device, presenter, target, effect, vertices, "empty, vertex input flipped", d =>
            AfterEmpty(d, c => c.SetVertexInputEXT(0, default(VertexInputBindingDescription2EXT), 0,
                Array.Empty<VertexInputAttributeDescription2EXT>())));
        Frame(device, presenter, target, effect, vertices, "empty, all of these flipped", d =>
            AfterEmpty(d, c =>
            {
                c.SetPrimitiveTopology(PrimitiveTopology.PointList);
                c.SetCullMode(CullModeFlagBits.FrontAndBack);
                c.SetFrontFace(d.FrontFace == FrontFace.Clockwise ? FrontFace.CounterClockwise : FrontFace.Clockwise);
                c.SetPolygonModeEXT(PolygonMode.Point);
                c.SetRasterizerDiscardEnable(true);
                c.SetDepthTestEnable(false);
                c.SetDepthWriteEnable(false);
                c.SetVertexInputEXT(0, default(VertexInputBindingDescription2EXT), 0,
                    Array.Empty<VertexInputAttributeDescription2EXT>());
            }));

        // What the draw after an empty execute needs: a draw before it, another pass before it, no blend or depth.
        var empty = (Action<GraphicsDevice>)(d => AfterEmpty(d, _ => { }));
        Frame(device, presenter, target, effect, vertices, "empty, the after draw twice", empty, d =>
        {
            Draw(d, effect, vertices, 0.5f, 0.5f, Green, "FlatInstanced", flat: true);
            Draw(d, effect, vertices, 0.5f, 0.5f, Green, "FlatInstanced", flat: true);
        });
        Frame(device, presenter, target, effect, vertices, "empty, a lit draw first", empty, d =>
        {
            Draw(d, effect, vertices, -0.5f, 0, Red, "LitInstanced", flat: false);
            Draw(d, effect, vertices, 0.5f, 0.5f, Green, "FlatInstanced", flat: true);
        });
        Frame(device, presenter, target, effect, vertices, "empty, the after draw opaque without depth", empty, d =>
            Draw(d, effect, vertices, 0.5f, 0.5f, Green, "FlatInstanced", flat: false));
        Frame(device, presenter, target, effect, vertices, "empty, the after draw blended without depth", empty, d =>
            Draw(d, effect, vertices, 0.5f, 0.5f, Green, "FlatInstanced", blend: true, depth: false, (uint)Corners.Length));
        Frame(device, presenter, target, effect, vertices, "empty, the after draw opaque with depth", empty, d =>
            Draw(d, effect, vertices, 0.5f, 0.5f, Green, "FlatInstanced", blend: false, depth: true, (uint)Corners.Length));
        Frame(device, presenter, target, effect, vertices, "empty, a draw of no vertices without depth first", empty, d =>
        {
            Draw(d, effect, vertices, 0.5f, 0.5f, Green, "FlatInstanced", blend: false, depth: false, 0);
            Draw(d, effect, vertices, 0.5f, 0.5f, Green, "FlatInstanced", flat: true);
        });
        Frame(device, presenter, target, effect, vertices, "empty, a draw of no vertices blended with depth first", empty, d =>
        {
            Draw(d, effect, vertices, 0.5f, 0.5f, Green, "FlatInstanced", blend: true, depth: true, 0);
            Draw(d, effect, vertices, 0.5f, 0.5f, Green, "FlatInstanced", flat: true);
        });
        Frame(device, presenter, target, effect, vertices, "empty, depth compare flipped", d =>
            AfterEmpty(d, c => c.SetDepthCompareOp(CompareOp.Never)));

        Frame(device, presenter, target, effect, vertices, "a flat draw recorded and executed", d =>
        {
            var recording = d.BeginRecording(null);
            Draw(d, effect, vertices, -0.5f, 0, Blue, "FlatInstanced", flat: true);
            d.EndRecording();
            d.ExecuteRecorded(recording);
            recording.Dispose();
        });
        Frame(device, presenter, target, effect, vertices, "a lit draw recorded and executed", d =>
        {
            var recording = d.BeginRecording(null);
            Draw(d, effect, vertices, -0.5f, 0, Red, "LitInstanced", flat: false);
            d.EndRecording();
            d.ExecuteRecorded(recording);
            recording.Dispose();
        });
        Frame(device, presenter, target, effect, vertices, "a lit draw recorded, not executed", d =>
        {
            var recording = d.BeginRecording(null);
            Draw(d, effect, vertices, -0.5f, 0, Red, "LitInstanced", flat: false);
            d.EndRecording();
            recording.Dispose();
        });
    }

    private static void Frame(GraphicsDevice device, GraphicsPresenter presenter, Texture target, Effect effect,
        Adamantium.Graphics.Buffer vertices, string way, Action<GraphicsDevice> between) =>
        Frame(device, presenter, target, effect, vertices, way, between,
            d => Draw(d, effect, vertices, 0.5f, 0.5f, Green, "FlatInstanced", flat: true));

    private static void Frame(GraphicsDevice device, GraphicsPresenter presenter, Texture target, Effect effect,
        Adamantium.Graphics.Buffer vertices, string way, Action<GraphicsDevice> between, Action<GraphicsDevice> after)
    {
        // Magenta, so nothing drawn tells apart from a draw that wrote black.
        device.ClearColor = Colors.Magenta;
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.MSAALevel = presenter.MSAALevel;
        device.Presenter = presenter;
        device.CullMode = CullModeFlagBits.None;

        if (!device.BeginDraw())
        {
            TestContext.Out.WriteLine($"{way}: BeginDraw refused");
            return;
        }

        device.SetViewports(new Viewport { Width = Size, Height = Size, MinDepth = 0, MaxDepth = 1 });
        device.SetScissors(new Rect2D { Offset = new Offset2D(), Extent = new Extent2D { Width = Size, Height = Size } });

        Draw(device, effect, vertices, 0.5f, -0.5f, Green, "FlatInstanced", flat: true);
        between(device);
        after(device);

        device.EndDraw();
        device.Submit();
        presenter.Present();
        device.FrameEnded();
        device.DeviceWaitIdle();

        using var image = target.ToImage();
        var pixels = new byte[Size * Size * 4];
        Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
        TestContext.Out.WriteLine($"{way}: {PixelAt(pixels, 75, 25)} | {PixelAt(pixels, 75, 75)} | {PixelAt(pixels, 25, 50)}");
    }

    private static void AfterEmpty(GraphicsDevice device, Action<CommandBuffer> flip)
    {
        var recording = device.BeginRecording(null);
        device.EndRecording();
        device.ExecuteRecorded(recording);
        flip(device.CurrentCommandBuffer);
        recording.Dispose();
    }

    // Binds nothing to the stages, as an execute's aftermath does, and has the next pass bind its shaders afresh.
    private static void Unbind(GraphicsDevice device, ShaderStageFlagBits[] stages)
    {
        device.BindShaders(device.CurrentCommandBuffer, stages, new ShaderEXT[stages.Length]);
        device.ShadersBound(new object());
    }

    // A flat draw is blended and depth-tested, as a tool's; a lit one opaque with no depth, as the recording's.
    private static void Draw(GraphicsDevice device, Effect effect, Adamantium.Graphics.Buffer vertices, float x, float y,
        Vector4F color, string pass, bool flat) =>
        Draw(device, effect, vertices, x, y, color, pass, blend: flat, depth: flat, (uint)Corners.Length);

    private static void Draw(GraphicsDevice device, Effect effect, Adamantium.Graphics.Buffer vertices, float x, float y,
        Vector4F color, string pass, bool blend, bool depth, uint vertexCount)
    {
        device.ColorBlendEnabled = blend;
        device.ColorBlendEquation = ColorBlendEquations.AlphaBlend;
        device.DepthTestEnabled = depth;
        device.DepthWriteEnable = depth;

        var instance = new float[FloatsPerInstance];
        var world = Matrix4x4.CreateScale<float>(0.2f) * Matrix4x4.CreateTranslation<float>(x, y, 0.5f);
        MemoryMarshal.Write(MemoryMarshal.AsBytes(instance.AsSpan(0, 16)), in world);
        MemoryMarshal.Write(MemoryMarshal.AsBytes(instance.AsSpan(16)), in color);

        effect.Parameters["Joints"].SetValue(device.UploadFrameData<Matrix4x4F>([]));
        effect.Parameters["Instances"].SetValue(device.UploadFrameData<float>(instance));
        device.VertexType = typeof(MeshVertex);
        device.PrimitiveTopology = PrimitiveTopology.TriangleList;
        effect.Techniques["Basic"].Passes[pass].Apply();
        device.Draw(vertices, vertexCount, 1);
    }

    private static MeshVertex[] Quad()
    {
        var quad = new MeshVertex[Corners.Length];
        for (var i = 0; i < Corners.Length; i++)
        {
            quad[i].Position = Corners[i];
        }

        return quad;
    }

    private static Vector4F PixelAt(byte[] pixels, int x, int y)
    {
        var at = (y * Size + x) * 4;
        return new Vector4F(pixels[at + 2] / 255f, pixels[at + 1] / 255f, pixels[at] / 255f, pixels[at + 3] / 255f);
    }
}
