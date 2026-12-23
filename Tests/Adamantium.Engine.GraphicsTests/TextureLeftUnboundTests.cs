using System;
using System.Linq;
using System.Runtime.InteropServices;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Vulkan;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A texture parameter nobody bound reads a stand-in of the kind the shader declares.</summary>
[TestFixture]
public class TextureLeftUnboundTests
{
    private const int Size = 16;

    [TestCase("Texture1D", "0.5")]
    [TestCase("Texture1DArray", "float2(0.5, 0)")]
    [TestCase("Texture2D", "float2(0.5, 0.5)")]
    [TestCase("Texture2DArray", "float3(0.5, 0.5, 0)")]
    [TestCase("Texture3D", "float3(0.5, 0.5, 0.5)")]
    [TestCase("TextureCube", "float3(1, 0, 0)")]
    [TestCase("TextureCubeArray", "float4(1, 0, 0, 0)")]
    public void ATextureOfAnyKind_LeftUnbound_RaisesNoValidationError(string kind, string at)
    {
        var compiled = EffectCompiler.Compile($$"""
            {{kind}} Source;
            SamplerState Linear;

            [shader("vertex")]
            float4 VS(uint id : SV_VertexID) : SV_Position
            {
                return float4(float2((id << 1) & 2, id & 2) * 2.0 - 1.0, 0.0, 1.0);
            }

            [shader("fragment")]
            float4 PS() : SV_Target
            {
                return float4(0.0, 1.0, Source.SampleLevel(Linear, {{at}}, 0.0).b, 1.0);
            }

            technique T { pass { VertexShader = VS; PixelShader = PS; } }
            """, $"LeftUnbound{kind}.fx");
        Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));

        // From the driver's binaries the layer is told nothing of what a shader declares, and finds nothing wrong.
        var isCaching = ShaderBinaryCache.Enabled;
        ShaderBinaryCache.Enabled = false;
        try
        {
            foreach (var model in (DescriptorModel[])[DescriptorModel.Sets, DescriptorModel.Heap])
            {
                Draw(compiled.EffectData, model);
            }
        }
        finally
        {
            ShaderBinaryCache.Enabled = isCaching;
        }
    }

    private static void Draw(EffectData data, DescriptorModel model)
    {
        var settings = GraphicsSettings.CreateDefault();
        settings.DescriptorModel = model;
        VulkanMainGraphicsDevice main;
        try
        {
            main = GpuFixture.CreateMain(settings, $"LeftUnbound{model}", true);
        }
        catch (ExtensionNotSupportedException) when (model == DescriptorModel.Heap)
        {
            return;
        }

        try
        {
            var device = main.CreateRenderDevice();
            using var effect = new Effect(device, data);
            using var presenter = device.CreatePresenter(
                new PresentationParameters(PresenterType.RenderTarget, Size, Size, IntPtr.Zero), "left_unbound");
            device.ClearColor = Colors.Black;
            device.SetRenderTargets(presenter.RenderTarget);
            device.SetDepthBuffer(presenter.DepthBuffer);
            device.MSAALevel = presenter.MSAALevel;
            device.Presenter = presenter;
            device.CullMode = CullMode.None;
            device.ColorBlendEnabled = false;

            var before = VulkanInstance.RecentValidationMessages.ToArray();
            Assert.That(device.BeginDraw(), Is.True);
            device.SetViewports(new Viewport<float>(0, 0, Size, Size, 0, 1));
            device.SetScissors(new Rectangle<int>(0, 0, Size, Size));
            device.VertexType = null;
            device.PrimitiveTopology = PrimitiveType.TriangleList;
            effect.Techniques[0].Passes[0].Apply();
            device.Draw(3, 1);
            device.EndDraw();
            device.Submit();
            presenter.Present();
            device.FrameEnded();
            device.DeviceWaitIdle();

            using var image = presenter.RenderTarget.ResolveTexture.ToImage();
            var green = Marshal.ReadByte(image.DataPointer, 1);
            Assert.Multiple(() =>
            {
                Assert.That(VulkanInstance.RecentValidationMessages.Except(before), Is.Empty, $"{model}");
                Assert.That(green, Is.EqualTo(255), "the shader drew");
            });
        }
        finally
        {
            main.OnFrameStarted();
            main.Dispose();
        }
    }
}
