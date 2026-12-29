using Adamantium.Core;
using Adamantium.EffectsCompiler;
using Adamantium.Engine.WebGpuTests.Scene;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;
using Buffer = Adamantium.Graphics.Buffer;
using Vector4F = Adamantium.Mathematics.Vector4<float>;

namespace Adamantium.Engine.MetalTests;

/// <summary>What draws are given: Metal reads it as the card draws, not as it is set.</summary>
[TestFixture]
public class DrawingTests
{
    private const string WholeTarget = """
        float4 Corner(uint id) { return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, 0.5, 1); }

        """;

    private IMainGraphicsDevice _metal;
    private IGraphicsDevice _device;
    private RenderTarget _target;

    [SetUp]
    public void OpenCard()
    {
        // Two numbers in the table of textures, so it grows with the third.
        _metal = Cards.OpenMetal(new GraphicsSettings { TextureArrayCapacity = 2 });
        _device = _metal.CreateRenderDevice();
        _target = RenderTarget.New(_device, 16, 16, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);
    }

    [TearDown]
    public void CloseCard() => _metal?.Dispose();

    // Shows that the read works, not that the back end's wait is needed: an M-series Mac keeps this order without it.
    [Test]
    public void AVertexShader_ReadsTheTexture_DrawnJustBefore()
    {
        using var slow = Compile(WholeTarget + """
            float4 VS(uint id : SV_VertexID) : SV_Position { return Corner(id); }
            float4 PS(float4 at : SV_Position) : SV_Target
            {
                float turned = at.x;
                for (int i = 0; i < 400; i++) turned = sin(turned) + at.y;
                return float4(turned > 1e9 ? 0 : 1, 1, 1, 1);
            }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """);
        using var moved = Compile(WholeTarget + """
            Texture2D Drawn;
            float4 VS(uint id : SV_VertexID, out float4 color : COLOR) : SV_Position
            {
                color = Drawn.Load(int3(2000, 2000, 0));
                return Corner(id);
            }
            float4 PS(float4 at : SV_Position, float4 color : COLOR) : SV_Target { return color; }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """);
        using var large = RenderTarget.New(_device, 2048, 2048, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);
        moved.Parameters["Drawn"].SetResource(large);

        Draw(() =>
        {
            _device.BeginRendering(new RenderingDescription
            {
                Colors = new IRenderTarget[] { large }, ColorLoad = LoadAction.Clear, ClearColor = Colors.Red
            });
            _device.SetViewports(new Viewport<float>(0, 0, 2048, 2048, 0, 1));
            _device.SetScissors(new Rectangle<int>(0, 0, 2048, 2048));
            DrawWhole(slow);
            _device.EndRendering();
            DrawWhole(moved);
        });

        Assert.That(ReadCorner(), Is.EqualTo(Colors.White));
    }

    // Read through a view of its depth, the copy is another texture to Metal than the one resolved into. One frame
    // of a thousand or so went wrong: a run may miss it, but never fails for nothing.
    [Test]
    public void TheDepthResolvedInAFrame_IsWhatItsShadersRead_NotTheFrameBefores()
    {
        const uint side = 2048;
        using var drawn = Compile("""
            float Depth;
            float4 VS(uint id : SV_VertexID) : SV_Position
            {
                return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, Depth, 1);
            }
            float4 PS(float4 at : SV_Position) : SV_Target { return 1; }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """);
        using var read = Compile(WholeTarget + """
            Texture2D Copy;
            uint* Stale;
            float Expected;
            float4 VS(uint id : SV_VertexID) : SV_Position { return Corner(id); }
            float4 PS(float4 at : SV_Position) : SV_Target
            {
                if (abs(Copy.Load(int3(at.xy, 0)).r - Expected) > 0.0001) InterlockedAdd(Stale[0], 1u);
                return 1;
            }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """);
        using var target = RenderTarget.New(_device, side, side, MSAALevel.X4, PixelFormat.R8G8B8A8_UNORM);
        using var depth = DepthStencilBuffer.New(_device, side, side, DepthFormat.Depth32Stencil8X24, MSAALevel.X4);
        using var copy = DepthStencilBuffer.NewReadable(_device, side, side, depth.SurfaceFormat, "Copy");
        using var stale = Buffer.New(_device, sizeof(uint), BufferUsageFlags.StorageBuffer,
            MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent);
        stale.SetData(new uint[1]);

        for (var frame = 0; frame < 3000; frame++)
        {
            var expected = frame % 2 == 0 ? 0.25f : 0.75f;
            _device.SetRenderTargets(target);
            _device.SetDepthBuffer(depth);
            Assert.That(_device.BeginDraw(beforeRenderPass: () => _device.ResolveDepthInto(copy)), Is.True);
            _device.SetViewports(new Viewport<float>(0, 0, side, side, 0, 1));
            _device.SetScissors(new Rectangle<int>(0, 0, (int)side, (int)side));
            _device.DepthTestEnabled = true;
            _device.DepthWriteEnable = true;
            _device.DepthCompareFunction = CompareFunction.Always;
            drawn.Parameters["Depth"].SetValue(expected);
            DrawWhole(drawn);

            _device.SuspendRendering();
            _device.CopyDepthBuffer(copy);
            _device.ResumeRendering();
            _device.DepthTestEnabled = false;
            _device.DepthWriteEnable = false;
            read.Parameters["Copy"].SetResource(copy.DepthTexture);
            read.Parameters["Stale"].SetValue(stale.GetDeviceAddress());
            read.Parameters["Expected"].SetValue(expected);
            DrawWhole(read);
            _device.EndDraw();
            _device.Submit();
            _device.FrameEnded();
        }

        _metal.WaitIdle();
        var pixels = new uint[1];
        stale.GetData(pixels);
        Assert.That(pixels[0], Is.Zero, "pixels that read the depth of another frame");
    }

    [Test]
    public void ATexture_NumberedAfterThePassIsApplied_IsFoundInTheGrownTable()
    {
        using var effect = Compile(WholeTarget + """
            [[vk::binding(0, 1)]] Texture2D Numbered[];
            uint Number;
            float4 VS(uint id : SV_VertexID) : SV_Position { return Corner(id); }
            float4 PS(float4 at : SV_Position) : SV_Target { return Numbered[Number].Load(int3(0, 0, 0)); }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """);
        const int last = 40;
        var colors = Enumerable.Range(0, last + 1)
            .Select(i => Texture.CreateFrom(_device, TextureTests.Describe(1, 1), [(byte)i, 0, 0, 255])).ToArray();
        effect.Parameters["Number"].SetValue((uint)last);

        Draw(() =>
        {
            Prepare();
            effect.Techniques[0].Passes[0].Apply();
            var numbers = colors.Select(_device.DescriptorManager.TextureIndex).ToArray();
            Assert.That(numbers[last], Is.EqualTo(last));
            _device.Draw(3, 1);
        });

        Assert.That(ReadCorner(), Is.EqualTo(new Color(last, 0, 0, 255)));
    }

    // Metal gives a new texture the number of one that is gone.
    [Test]
    public void ATextureMadeAfterAnotherIsGone_IsTheOneDrawn()
    {
        using var effect = Compile(WholeTarget + """
            Texture2D Picture;
            float4 VS(uint id : SV_VertexID) : SV_Position { return Corner(id); }
            float4 PS(float4 at : SV_Position) : SV_Target { return Picture.Load(int3(0, 0, 0)); }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """);

        // Of another size each, so that it is not in the place of the one before.
        foreach (var (size, color) in new[] { (16u, Colors.Red), (256u, Colors.Lime), (64u, Colors.Blue) })
        {
            var pixels = Enumerable.Repeat(new[] { color.R, color.G, color.B, color.A }, (int)(size * size));
            using (var picture = Texture.CreateFrom(_device, TextureTests.Describe(size, size),
                       pixels.SelectMany(pixel => pixel).ToArray()))
            {
                effect.Parameters["Picture"].SetResource(picture);
                Draw(() => DrawWhole(effect));
                Assert.That(ReadCorner(), Is.EqualTo(color));
            }

            _metal.WaitIdle();
            _metal.ReleaseRetired();
        }
    }

    [Test]
    public void OutputsDeclaredAsAnArray_AreWrittenToEachTarget()
    {
        using var effect = Compile(WholeTarget + """
            struct Outputs { float4 Colors[3] : SV_Target0; };
            float4 VS(uint id : SV_VertexID) : SV_Position { return Corner(id); }
            Outputs PS(float4 at : SV_Position)
            {
                Outputs outputs;
                outputs.Colors[0] = float4(1, 0, 0, 1);
                outputs.Colors[1] = float4(0, 1, 0, 1);
                outputs.Colors[2] = float4(0, 0, 1, 1);
                return outputs;
            }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """);
        var targets = Enumerable.Range(0, 3)
            .Select(_ => RenderTarget.New(_device, 16, 16, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM)).ToArray();

        Draw(() =>
        {
            _device.BeginRendering(new RenderingDescription
            {
                Colors = [.. targets], ColorLoad = LoadAction.Clear, ClearColor = Colors.Black
            });
            DrawWhole(effect);
            _device.EndRendering();
        });

        Assert.That(targets.Select(ReadCorner), Is.EqualTo(new[] { Colors.Red, new Color(0, 255, 0, 255), Colors.Blue }));
    }

    [Test]
    public void AVertexShaderWithAsManyBuffersAsMetalTakes_IsRefusedVertexBuffersOfItsOwn()
    {
        var names = Enumerable.Range(0, 31).Select(i => $"Buffer{i}").ToArray();
        using var effect = Compile($$"""
            {{string.Concat(names.Select(name => $"StructuredBuffer<float> {name};"))}}
            float4 VS(float3 at : POSITION) : SV_Position { return float4(at, {{string.Join("+", names.Select(name => $"{name}[0]"))}}); }
            float4 PS(float4 at : SV_Position) : SV_Target { return 1; }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """);
        using var vertices = Buffer.Vertex.New(_device, new Place[3]);

        Draw(() =>
        {
            Prepare();
            _device.SetVertexTypes(typeof(Place));
            _device.SetVertexBuffer(vertices);
            effect.Techniques[0].Passes[0].Apply();
            Assert.That(() => _device.Draw(3, 1),
                Throws.InstanceOf<NotSupportedException>().With.Message.Contains("more than the 31"));
        });
    }

    [Test]
    public void ARenderingOutsideAFrame_IsRefused_AndLeavesNothingBehind()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Render, Throws.InvalidOperationException);
            Assert.That(() => _device.SubmitCompute(Render), Throws.InvalidOperationException);
        });

        _device.ClearColor = Colors.Green;
        Draw(() => { });

        Assert.That(ReadCorner(), Is.EqualTo(Colors.Green));
    }

    // As when an application closes from within a frame: what the frame draws with goes before the frame does.
    [Test]
    public void TheCard_IsDisposedWithAFrameOpen()
    {
        var effect = Compile(WholeTarget + """
            float4 VS(uint id : SV_VertexID) : SV_Position { return Corner(id); }
            float4 PS(float4 at : SV_Position) : SV_Target { return 1; }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """);
        _device.SetRenderTargets(_target);
        Assert.That(_device.BeginDraw(), Is.True);
        DrawWhole(effect);
        effect.Dispose();

        Assert.That(_metal.Dispose, Throws.Nothing);
        Assert.That(_metal.IsLost, Is.False);
    }

    // The frame before is still drawn as its device goes, and another device lets go of what was retired.
    [Test]
    public void ADevice_IsRemovedWithAFrameInFlight()
    {
        var effect = Compile(WholeTarget + """
            float4 VS(uint id : SV_VertexID) : SV_Position { return Corner(id); }
            float4 PS(float4 at : SV_Position) : SV_Target
            {
                float turned = at.x;
                for (int i = 0; i < 200000; i++) turned = sin(turned) + at.y;
                return float4(turned > 1e9 ? 0 : 1, 1, 1, 1);
            }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """);
        Draw(() => DrawWhole(effect));
        effect.Dispose();
        var releases = 0;
        ((DisposableObject)_device).Disposing += (_, _) =>
        {
            _metal.ReleaseRetired();
            releases++;
        };

        _metal.RemoveDevice(_device);

        Assert.That(releases, Is.EqualTo(1));
        Assert.That(_metal.GraphicsDevices, Is.Empty);
        Assert.That(_metal.IsLost, Is.False);
    }

    // The state a rendering is in is not set again, so what one leaves behind must not be taken for the next one's.
    [Test]
    public void ARendering_BeginsInAStateOfItsOwn_AndTakesAnotherAfterADepthClear()
    {
        using var effect = Compile("""
            float4 Color;
            float4 VS(uint id : SV_VertexID) : SV_Position
            {
                return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, 1.5, 1);
            }
            float4 PS(float4 at : SV_Position) : SV_Target { return Color; }
            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """);
        using var depth = DepthStencilBuffer.New(_device, 16, 16, DepthFormat.Depth32Stencil8X24, MSAALevel.None);

        // Past the far plane: seen only where depth is clamped.
        foreach (var (first, last, expected) in new[]
                 {
                     (true, true, Colors.Blue), (true, false, Colors.Red), (false, true, Colors.Blue),
                     (false, false, Colors.Black)
                 })
        {
            Draw(() =>
            {
                _device.BeginRendering(new RenderingDescription
                {
                    Colors = new IRenderTarget[] { _target }, Depth = depth, ColorLoad = LoadAction.Clear,
                    DepthLoad = LoadAction.Clear, ClearColor = Colors.Black
                });
                _device.DepthClampEnable = first;
                effect.Parameters["Color"].SetValue(new Vector4F(1, 0, 0, 1));
                DrawWhole(effect);
                _device.ClearDepthInRect(new Rectangle<int>(4, 4, 8, 8), 1);
                _device.DepthClampEnable = last;
                effect.Parameters["Color"].SetValue(new Vector4F(0, 0, 1, 1));
                DrawWhole(effect);
                _device.EndRendering();
            });
            Assert.That(ReadCorner(), Is.EqualTo(expected), $"clamped: {first}, then {last}");
        }
    }

    private void Render()
    {
        _device.BeginRendering(new RenderingDescription
        {
            Colors = new IRenderTarget[] { _target }, ColorLoad = LoadAction.Clear, ClearColor = Colors.Red
        });
        _device.EndRendering();
    }

    private void Draw(Action record)
    {
        _device.SetRenderTargets(_target);
        Assert.That(_device.BeginDraw(), Is.True);
        record();
        _device.EndDraw();
        _device.Submit();
        _device.FrameEnded();
    }

    private void DrawWhole(Effect effect)
    {
        Prepare();
        effect.Techniques[0].Passes[0].Apply();
        _device.Draw(3, 1);
    }

    private void Prepare()
    {
        _device.SetVertexTypes();
        _device.PrimitiveTopology = PrimitiveType.TriangleList;
        _device.ColorBlendEnabled = false;
    }

    private Color ReadCorner() => ReadCorner(_target);

    private static Color ReadCorner(RenderTarget target)
    {
        using var image = target.ToImage();
        return TextureTests.ReadPixel(image);
    }

    private Effect Compile(string source)
    {
        var compiled = EffectCompiler.Compile(source, "Drawing.fx");
        Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));
        return new Effect(_device, compiled.EffectData);
    }
}
