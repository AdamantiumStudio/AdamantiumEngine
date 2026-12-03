using NUnit.Framework;
using System.IO;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Presentation;
using Adamantium.Graphics.Effects;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Vulkan.Core;

namespace Adamantium.Engine.GraphicsTests
{
    [TestFixture]
    public class EffectTests
    {
        [TearDown]
        public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

        [Test]
        public void EffectLoadingTest()
        {
            var main = GpuFixture.Main;
            var device = GpuFixture.CreateRenderDevice();
            var effect = Effect.CompileFromFile(Path.Combine("EffectsData", "FontEffect.fx"), device);
        }

        // Line-rendering Step A3a (cheap de-risk before the full dispatch harness): just compiling+loading the
        // compute effect exercises the two biggest unknowns - that Slang compiles the BDA compute (uint* from a
        // uint64 device address) and that the driver creates a COMPUTE shader-object (vkCreateShadersEXT) on this GPU.
        // If this throws, the dispatch harness isn't worth building yet; if it passes, the rest is plumbing.
        [Test]
        public void ComputeShaderCompilesAndCreates()
        {
            var main = GpuFixture.Main;
            var device = GpuFixture.CreateRenderDevice();
            var effect = Effect.CompileFromFile(Path.Combine("EffectsData", "ComputeSmoke.fx"), device);

            Assert.That(effect, Is.Not.Null);
            Assert.That(effect.Techniques.Count, Is.GreaterThan(0), "compute technique should be present");
        }

        // A render device's constants live until ITS next frame. The main device's frame end used to rewind every device's
        // pool, so a device recording beside the window's loop got its earlier draws' constants overwritten by its later
        // ones.
        [Test]
        public void TheMainDevicesFrameEnd_LeavesARenderDevicesConstantsAlone()
        {
            var device = (GraphicsDevice)GpuFixture.CreateRenderDevice();
            using var effect = Effect.CompileFromFile(Path.Combine("EffectsData", "FontEffect.fx"), device);
            var pool = device.CurrentBufferPool;
            var first = pool.Allocate(64, 16);

            GpuFixture.Main.OnFrameFinished();
            var second = pool.Allocate(64, 16);

            Assert.That(second.Page != first.Page || second.Offset >= first.Offset + 64, Is.True,
                "the second constants landed on the first ones");
        }

        // A buffer of its own is asked of system memory. The next use of the pool takes one again for data of its size
        // first, then of half its size, but not of a quarter; one it did not take waits for the frames in flight and is
        // then disposed of. Two in one use are two buffers.
        [Test]
        public void ABufferOfItsOwn_IsTakenAgainWhileNeeded_AndDisposedOnceNot()
        {
            var device = GpuFixture.CreateRenderDevice();
            using var pool = new EffectPass.DynamicBufferPool(device, 1024);

            var twice = pool.Allocate(3000, 16).Page;
            var same = pool.Allocate(1500, 16).Page;
            var fourTimes = pool.Allocate(6000, 16).Page;
            pool.Reset();
            var first = pool.Allocate(1500, 16).Page;
            var second = pool.Allocate(1500, 16).Page;
            var third = pool.Allocate(1500, 16).Page;
            pool.Reset();
            var waitsForTheFrames = !fourTimes.IsDisposed;
            GpuFixture.Main.OnFrameStarted();
            var keptWhileNeeded = !same.IsDisposed && !twice.IsDisposed && !third.IsDisposed;
            pool.Reset();
            GpuFixture.Main.OnFrameStarted();

            Assert.Multiple(() =>
            {
                Assert.That(twice.TotalSize, Is.EqualTo(4096UL), "a power of two");
                Assert.That(twice.MemoryFlags, Is.EqualTo((MemoryPropertyFlags)BufferMemoryUsage.StreamFromCpuToGpu));
                Assert.That(first, Is.SameAs(same), "its own size first");
                Assert.That(second, Is.SameAs(twice), "then twice its size");
                Assert.That(third, Is.Not.SameAs(fourTimes), "not four times its size");
                Assert.That(waitsForTheFrames, Is.True, "not disposed of while frames may read it");
                Assert.That(fourTimes.IsDisposed, Is.True, "disposed of after a use without it");
                Assert.That(keptWhileNeeded, Is.True);
                Assert.That(same.IsDisposed && twice.IsDisposed && third.IsDisposed, Is.True,
                    "disposed of once the next use did not take them");
            });
        }

        // More than a page holds gets a buffer of its own; the pages go on where they were, and after a reset the frame
        // starts on the first page again.
        [Test]
        public void AnUploadLargerThanAPage_GetsABufferOfItsOwn_AndThePagesGoOn()
        {
            var device = GpuFixture.CreateRenderDevice();
            using var pool = new EffectPass.DynamicBufferPool(device, 1024);
            var first = pool.Allocate(64, 16);

            var large = pool.Allocate(4096, 16);
            var next = pool.Allocate(64, 16);
            pool.Reset();
            var afterReset = pool.Allocate(64, 16);

            Assert.Multiple(() =>
            {
                Assert.That(large.Page, Is.Not.SameAs(first.Page));
                Assert.That(large.Page.TotalSize, Is.GreaterThanOrEqualTo(4096UL));
                Assert.That(next.Page, Is.SameAs(first.Page), "the large upload took no room of the pages");
                Assert.That(next.Offset, Is.GreaterThanOrEqualTo(first.Offset + 64));
                Assert.That(afterReset.Page, Is.SameAs(first.Page));
                Assert.That(afterReset.Offset, Is.Zero);
            });
        }

        // A texture a pass declares but nobody bound reads the stand-in. One never set wrote no index at all, so the shader
        // read heap slot 0 - and once the texture there was freed, the device was lost. One set to null, or whose texture
        // was disposed, kept pointing at that texture's slot.
        [TestCase("never set")]
        [TestCase("set to null")]
        [TestCase("disposed")]
        public void ATextureNotBoundToALiveOne_ReadsTheStandIn(string how)
        {
            const string source = @"
Texture2D Source;
float4* Output;
[shader(""compute"")]
[numthreads(1, 1, 1)]
void CS(uint3 tid : SV_DispatchThreadID) { Output[0] = Source.Load(int3(0, 0, 0)); }
technique T { pass P { ComputeShader = CS; } }
";
            var compiled = EffectCompiler.Compile(source, "UnboundSource.fx");
            Assert.That(compiled.HasErrors, Is.False);
            var device = GpuFixture.CreateRenderDevice();
            using var effect = new Effect(device, compiled.EffectData);
            var pass = effect.Techniques[0].Passes[0];

            var texture = device.CreateTexture(new TextureDescription
            {
                Width = 1, Height = 1, Depth = 1, ArrayLayers = 1, MipLevels = 1, Samples = MSAALevel.None,
                Format = Format.R8G8B8A8_UNORM, InitialLayout = ImageLayout.Undefined,
                DesiredImageLayout = ImageLayout.ShaderReadOnlyOptimal, ImageType = ImageType._2d,
                ImageAspect = ImageAspectFlagBits.ColorBit, ImageTiling = ImageTiling.Optimal,
                Usage = ImageUsageFlagBits.SampledBit | ImageUsageFlagBits.TransferDstBit,
                Dimension = TextureDimension.Texture2D
            }, [0, 255, 0, 255]);

            if (how != "never set") effect.Parameters["Source"].SetResource(texture);
            if (how == "set to null") effect.Parameters["Source"].SetResource<ITexture>((ITexture)null);
            if (how == "disposed") texture.Dispose();

            var prms = new PresentationParameters(PresenterType.RenderTarget, 16, 16, System.IntPtr.Zero);
            using var presenter = GraphicsPresenter.Create(device, prms, "unbound_source");
            device.SetRenderTargets(presenter.RenderTarget);
            device.SetDepthBuffer(presenter.DepthBuffer);
            device.Presenter = presenter;

            Assert.That(device.BeginDraw(beforeRenderPass: _ => pass.Apply()), Is.True);
            device.EndDraw();
            device.Submit();
            device.FrameEnded();
            device.DeviceWaitIdle();
            if (how != "disposed") texture.Dispose();

            Assert.That(pass.ResourcesBound, Is.False, "the pass has to know it read the stand-in");
        }

        // Left empty on purpose - this pass's shader does not read it: the stand-in all the same, but not a resource
        // missing, so the pass counts its resources bound. A texture set there afterwards is bound as ever.
        [Test]
        public void ATextureLeftUnboundOnPurpose_ReadsTheStandIn_AndIsNoResourceMissing()
        {
            const string source = @"
Texture2D Source;
float4* Output;
[shader(""compute"")]
[numthreads(1, 1, 1)]
void CS(uint3 tid : SV_DispatchThreadID) { Output[0] = Source.Load(int3(0, 0, 0)); }
technique T { pass P { ComputeShader = CS; } }
";
            var compiled = EffectCompiler.Compile(source, "LeftUnboundSource.fx");
            Assert.That(compiled.HasErrors, Is.False);
            var device = GpuFixture.CreateRenderDevice();
            using var effect = new Effect(device, compiled.EffectData);
            var pass = effect.Techniques[0].Passes[0];
            var prms = new PresentationParameters(PresenterType.RenderTarget, 16, 16, System.IntPtr.Zero);
            using var presenter = GraphicsPresenter.Create(device, prms, "left_unbound_source");
            device.SetRenderTargets(presenter.RenderTarget);
            device.SetDepthBuffer(presenter.DepthBuffer);
            device.Presenter = presenter;

            effect.Parameters["Source"].SetResource(GraphicsResource.UnboundResource);
            Draw();
            var leftUnbound = pass.ResourcesBound;
            effect.Parameters["Source"].SetResource<ITexture>((ITexture)null);
            Draw();

            Assert.Multiple(() =>
            {
                Assert.That(leftUnbound, Is.True, "left empty on purpose, nothing is missing");
                Assert.That(pass.ResourcesBound, Is.False, "set to null it is a resource not bound again");
            });

            void Draw()
            {
                Assert.That(device.BeginDraw(beforeRenderPass: _ => pass.Apply()), Is.True);
                device.EndDraw();
                device.Submit();
                device.FrameEnded();
                device.DeviceWaitIdle();
            }
        }

        // A storage buffer nobody bound reads a buffer of zeros. On the descriptor heap it wrote no index at all, so the
        // shader read whatever buffer was in heap slot 0, and the pass did not know.
        [Test]
        public void AStorageBufferNobodyBound_ReadsZeros_AndThePassKnows()
        {
            const string source = @"
StructuredBuffer<float4> Source;
float4* Output;
[shader(""compute"")]
[numthreads(1, 1, 1)]
void CS(uint3 tid : SV_DispatchThreadID) { Output[0] = Source[0] + 1; }
technique T { pass P { ComputeShader = CS; } }
";
            var compiled = EffectCompiler.Compile(source, "UnboundBuffer.fx");
            Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));
            var device = GpuFixture.CreateRenderDevice();
            var gd = (GraphicsDevice)device;
            using var effect = new Effect(device, compiled.EffectData);
            var pass = effect.Techniques[0].Passes[0];
            using var output = Adamantium.Graphics.Buffer.New(gd, 16,
                BufferUsageFlags.StorageBuffer | BufferUsageFlags.ShaderDeviceAddress,
                MemoryPropertyFlags.HostVisible | MemoryPropertyFlags.HostCoherent);
            output.SetData(new Vector4F[1]);
            effect.Parameters["Output"].SetValue(output.GetDeviceAddress());

            var prms = new PresentationParameters(PresenterType.RenderTarget, 16, 16, System.IntPtr.Zero);
            using var presenter = GraphicsPresenter.Create(device, prms, "unbound_buffer");
            device.SetRenderTargets(presenter.RenderTarget);
            device.SetDepthBuffer(presenter.DepthBuffer);
            device.Presenter = presenter;

            Assert.That(device.BeginDraw(beforeRenderPass: _ =>
            {
                pass.Apply();
                gd.Dispatch(1);
                gd.BufferBarrier(output,
                    PipelineStageFlagBits2.ComputeShaderBit, AccessFlagBits2.ShaderWriteBit,
                    PipelineStageFlagBits2.HostBit, AccessFlagBits2.HostReadBit);
            }), Is.True);
            device.EndDraw();
            device.Submit();
            device.FrameEnded();
            device.DeviceWaitIdle();

            var read = new Vector4F[1];
            output.GetData(read);
            Assert.Multiple(() =>
            {
                Assert.That(read[0], Is.EqualTo(new Vector4F(1, 1, 1, 1)), "zeros, plus one");
                Assert.That(pass.ResourcesBound, Is.False, "the pass has to know it read the stand-in");
            });
        }

        // A clone was a copy of the object: its generated properties were the original's parameters, it shared the
        // original's dispose lock, disposing it took the original off the device's resources, and the resources bound
        // to the original never reached the clone's draws.
        [Test]
        public void AClone_HasItsOwnParameters_WithTheOriginalsValues_AndGoesAlone()
        {
            var device = GpuFixture.CreateRenderDevice();
            var registry = device.MainDevice.ShaderHotReload;
            using var original = new Adamantium.FX.SpriteEffect(device);
            var transform = Matrix4x4.CreateTranslation<float>(1, 2, 3);
            original.MatrixTransform.SetValue(transform);
            original.TextureSampler.SetResource(SamplerStates.LinearClampToEdge);

            var clone = original.Clone();

            Assert.Multiple(() =>
            {
                Assert.That(clone.MatrixTransform, Is.Not.SameAs(original.MatrixTransform));
                Assert.That(clone.MatrixTransform.GetValue<Matrix4x4F>(), Is.EqualTo(transform));
                Assert.That(clone.ResourceLinker.GetBoundValues(clone.TextureSampler.ParameterDescription),
                    Is.EqualTo(new object[] { SamplerStates.LinearClampToEdge }), "the bound sampler goes with it");
                Assert.That(registry.GetEffects(device), Does.Contain(clone));
            });

            clone.MatrixTransform.SetValue(Matrix4x4F.Identity);
            clone.Dispose();

            Assert.Multiple(() =>
            {
                Assert.That(original.MatrixTransform.GetValue<Matrix4x4F>(), Is.EqualTo(transform));
                Assert.That(original.IsDisposed, Is.False);
                Assert.That(registry.GetEffects(device), Does.Contain(original).And.Not.Contain(clone));
            });
        }

        // Two effects sharing a stage word for word are both made and both held among the device's live effects until
        // disposed. The second used to be refused: every shader was named after its effect, and one shader under two names
        // read as a clash.
        [Test]
        public void TwoEffectsSharingAStage_AreBothLiveUntilDisposed()
        {
            const string source = @"
float4 VS(float4 p : POSITION) : SV_Position { return p; }
float4 PS(float4 p : SV_Position) : SV_Target0 { return p; }
technique T { pass P { VertexShader = VS; PixelShader = PS; } }
";
            var first = EffectCompiler.Compile(source, "First.fx");
            var second = EffectCompiler.Compile(source.Replace("SV_Target0 { return p; }", "SV_Target0 { return p * 0.5; }"), "Second.fx");
            Assert.That(first.HasErrors || second.HasErrors, Is.False);
            var device = GpuFixture.CreateRenderDevice();
            var registry = device.MainDevice.ShaderHotReload;
            var firstEffect = new Effect(device, first.EffectData);
            var secondEffect = new Effect(device, second.EffectData);

            Assert.That(registry.GetEffects(device), Does.Contain(firstEffect).And.Contain(secondEffect));

            firstEffect.Dispose();
            secondEffect.Dispose();

            Assert.That(registry.GetEffects(device), Does.Not.Contain(firstEffect).And.Not.Contain(secondEffect));
        }
    }
}
