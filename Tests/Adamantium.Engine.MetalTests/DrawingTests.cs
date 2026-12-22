using Adamantium.Core;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;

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

    [Test]
    public void ATexture_NumberedAfterThePassIsApplied_IsFoundInTheGrownTable()
    {
        using var effect = Compile(WholeTarget + """
            Texture2D Numbered[];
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

    private Color ReadCorner()
    {
        using var image = _target.ToImage();
        return TextureTests.ReadPixel(image);
    }

    private Effect Compile(string source)
    {
        var compiled = EffectCompiler.Compile(source, "Drawing.fx", targets: EffectTargets.Metal);
        Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));
        return new Effect(_device, compiled.EffectData);
    }
}
