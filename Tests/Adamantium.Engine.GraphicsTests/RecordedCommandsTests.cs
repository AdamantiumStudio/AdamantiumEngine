using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>Commands recorded once and executed from the recording, as a scene's UI root is: what the frame draws after
/// them, in the same pass, still lands.</summary>
[TestFixture]
public class RecordedCommandsTests
{
    private const int Size = 100;
    private const int FloatsPerInstance = 20;

    private const string FullScreen = """
        [shader("vertex")]
        float4 FullVS(uint id : SV_VertexID) : SV_Position
        {
            return float4(float2((id << 1) & 2, id & 2) * 2.0 - 1.0, 0.5, 1.0);
        }

        [shader("fragment")]
        float4 GreenPS() : SV_Target
        {
            return float4(0.0, 1.0, 0.0, 1.0);
        }

        technique FullScreen
        {
            pass Draw
            {
                VertexShader = FullVS;
                PixelShader = GreenPS;
            }
        }
        """;

    private static readonly Vector3F[] Corners =
        [new(-1, -1, 0), new(1, -1, 0), new(-1, 1, 0), new(-1, 1, 0), new(1, -1, 0), new(1, 1, 0)];

    private static readonly Vector4F Red = new(1, 0, 0, 1);
    private static readonly Vector4F Green = new(0, 1, 0, 1);

    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    // The draw after the recording is drawn as one before it was, and the recording drew otherwise in between: the
    // frame's own buffer must not be taken to still have the earlier draw's state.
    [TestCase(false)]
    [TestCase(true)]
    public void ADrawAfterAnExecutedRecording_DrawsAsItsOwnState_NotTheRecordingsState(bool indexed)
    {
        var device = GpuFixture.CreateRenderDevice();
        Assume.That(device.SupportsRecordedCommands, "the device cannot record secondary command buffers");

        using var effect = Effect.CompileFromFile(Path.Combine("EffectsData", "BasicEffect.fx"), device);
        var parameters = effect.Parameters;
        parameters["viewProjection"].SetValue(Matrix4x4F.Identity);
        parameters["view"].SetValue(Matrix4x4F.Identity);
        parameters["JointCount"].SetValue(0u);

        using var vertices = Adamantium.Graphics.Buffer.Vertex.New(device, Quad());
        using var indices = Adamantium.Graphics.Buffer.Index.New(device, new uint[] { 0, 1, 2, 3, 4, 5 });
        var presentation = new PresentationParameters(PresenterType.RenderTarget, Size, Size, IntPtr.Zero);
        using var presenter = GraphicsPresenter.Create(device, presentation, "recorded_commands");
        var target = (Texture)presenter.RenderTarget.ResolveTexture;
        var drawn = new Quads(device, effect, vertices, indexed ? indices : default);

        var slots = (int)Math.Max(1, device.MaxFramesInFlight);
        var recorded = new Dictionary<int, IRecordedCommands>();
        var hashes = new ulong[slots];

        for (var frame = 0; frame < slots * 3; frame++)
        {
            device.ClearColor = Colors.Black;
            device.SetRenderTargets(presenter.RenderTarget);
            device.SetDepthBuffer(presenter.DepthBuffer);
            device.MSAALevel = presenter.MSAALevel;
            device.Presenter = presenter;
            device.CullMode = CullModeFlagBits.None;

            Assert.That(device.BeginDraw(), Is.True);
            device.SetViewports(new Viewport { Width = Size, Height = Size, MinDepth = 0, MaxDepth = 1 });
            device.SetScissors(new Rect2D { Offset = new Offset2D(), Extent = new Extent2D { Width = Size, Height = Size } });

            drawn.Tool(0.5f, -0.5f);

            var slot = (int)(device.CurrentFrame % (uint)slots);
            var executed = false;
            if (recorded.TryGetValue(slot, out var earlier) && earlier.IsReusable)
            {
                device.BeginFingerprint();
                ulong fingerprint;
                try
                {
                    drawn.Recorded();
                }
                finally
                {
                    fingerprint = device.EndFingerprint();
                }

                if (fingerprint == hashes[slot])
                {
                    device.ExecuteRecorded(earlier);
                    executed = true;
                }
            }

            if (!executed)
            {
                var hadOne = recorded.TryGetValue(slot, out var old);
                var recording = device.BeginRecording(old);
                if (hadOne && !ReferenceEquals(recording, old)) old.Dispose();
                recorded[slot] = recording;
                drawn.Recorded();
                hashes[slot] = device.EndRecording();
                device.ExecuteRecorded(recording);
            }

            drawn.Tool(0.5f, 0.5f);

            device.EndDraw();
            device.Submit();
            presenter.Present();
            device.FrameEnded();
            device.DeviceWaitIdle();

            using var image = target.ToImage();
            var pixels = new byte[Size * Size * 4];
            Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);

            var how = executed ? "executed" : "recorded";
            Assert.Multiple(() =>
            {
                Assert.That(PixelAt(pixels, 75, 25), Is.EqualTo(Green).Using<Vector4F>(Near), $"frame {frame}: the draw before");
                Assert.That(PixelAt(pixels, 75, 75), Is.EqualTo(Green).Using<Vector4F>(Near),
                    $"frame {frame} ({how}): the same draw after the recording");
            });
        }

        foreach (var each in recorded.Values)
        {
            each.Dispose();
        }
    }

    // Drawn without vertex buffers, the recording knows nothing of one bound before it: that one goes, and the recording
    // is executed on. The validation layer, where it runs, tells of a buffer gone from under it.
    [Test]
    public void ARecording_OutlivesAVertexBufferBoundBeforeIt()
    {
        var device = GpuFixture.CreateRenderDevice();
        Assume.That(device.SupportsRecordedCommands, "the device cannot record secondary command buffers");

        using var effect = new Effect(device, EffectCompiler.Compile(FullScreen, "FullScreen.fx").EffectData);
        var vertices = Adamantium.Graphics.Buffer.Vertex.New(device, Quad());
        using var presenter = GraphicsPresenter.Create(device,
            new PresentationParameters(PresenterType.RenderTarget, Size, Size, IntPtr.Zero), "recording_outlives");
        var recorded = new Dictionary<uint, IRecordedCommands>();
        var slots = Math.Max(1, device.MaxFramesInFlight);
        var before = VulkanInstance.RecentValidationMessages;

        for (var frame = 0; frame < slots; frame++)
        {
            DrawFrame(device, presenter, () =>
            {
                device.VertexType = typeof(MeshVertex);
                device.SetVertexBuffer(vertices);
                var recording = device.BeginRecording(null);
                device.VertexType = null;
                device.PrimitiveTopology = PrimitiveTopology.TriangleList;
                effect.Techniques[0].Passes[0].Apply();
                device.Draw(3, 1);
                device.EndRecording();
                device.ExecuteRecorded(recording);
                recorded.Add(device.CurrentFrame, recording);
            });
        }

        vertices.Dispose();
        for (var frame = 0; frame < slots; frame++)
        {
            DrawFrame(device, presenter, () => device.ExecuteRecorded(recorded[device.CurrentFrame]));
        }

        using var image = ((Texture)presenter.RenderTarget.ResolveTexture).ToImage();
        var pixels = new byte[Size * Size * 4];
        Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
        Assert.Multiple(() =>
        {
            Assert.That(PixelAt(pixels, 50, 50), Is.EqualTo(Green).Using<Vector4F>(Near));
            Assert.That(VulkanInstance.RecentValidationMessages, Is.EqualTo(before));
        });

        foreach (var each in recorded.Values)
        {
            each.Dispose();
        }
    }

    private static void DrawFrame(IGraphicsDevice device, GraphicsPresenter presenter, Action draw)
    {
        device.ClearColor = Colors.Black;
        device.SetRenderTargets(presenter.RenderTarget);
        device.SetDepthBuffer(presenter.DepthBuffer);
        device.MSAALevel = presenter.MSAALevel;
        device.Presenter = presenter;
        device.CullMode = CullModeFlagBits.None;
        ((GraphicsDevice)device).ColorBlendEnabled = false;

        Assert.That(device.BeginDraw(), Is.True);
        device.SetViewports(new Viewport { Width = Size, Height = Size, MinDepth = 0, MaxDepth = 1 });
        device.SetScissors(new Rect2D { Offset = new Offset2D(), Extent = new Extent2D { Width = Size, Height = Size } });
        draw();
        device.EndDraw();
        device.Submit();
        presenter.Present();
        device.FrameEnded();
        device.DeviceWaitIdle();
    }

    // A tool's flat quad, blended and depth-tested; and what the recording draws: lit, opaque, no depth.
    private sealed class Quads(IGraphicsDevice device, Effect effect, Adamantium.Graphics.Buffer vertices,
        Adamantium.Graphics.Buffer indices)
    {
        public void Tool(float x, float y)
        {
            var gd = (GraphicsDevice)device;
            gd.ColorBlendEnabled = true;
            gd.ColorBlendEquation = ColorBlendEquations.AlphaBlend;
            device.DepthTestEnabled = true;
            device.DepthWriteEnable = true;
            Draw(x, y, Green, "FlatInstanced");
        }

        public void Recorded()
        {
            var gd = (GraphicsDevice)device;
            gd.ColorBlendEnabled = false;
            device.DepthTestEnabled = false;
            device.DepthWriteEnable = false;
            Draw(-0.5f, 0, Red, "LitInstanced");
        }

        private void Draw(float x, float y, Vector4F color, string pass)
        {
            var instance = new float[FloatsPerInstance];
            var world = Matrix4x4.CreateScale<float>(0.2f) * Matrix4x4.CreateTranslation<float>(x, y, 0.5f);
            MemoryMarshal.Write(MemoryMarshal.AsBytes(instance.AsSpan(0, 16)), in world);
            MemoryMarshal.Write(MemoryMarshal.AsBytes(instance.AsSpan(16)), in color);

            effect.Parameters["Joints"].SetValue(device.UploadFrameData<Matrix4x4F>([]));
            effect.Parameters["Instances"].SetValue(device.UploadFrameData<float>(instance));
            device.VertexType = typeof(MeshVertex);
            device.PrimitiveTopology = PrimitiveTopology.TriangleList;
            effect.Techniques["Basic"].Passes[pass].Apply();
            if (indices != default)
            {
                device.DrawIndexed(vertices, indices);
            }
            else
            {
                ((GraphicsDevice)device).Draw(vertices, (uint)Corners.Length, 1);
            }
        }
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

    private static int Near(Vector4F a, Vector4F b) => (a - b).Length() < 0.02f ? 0 : 1;
}
