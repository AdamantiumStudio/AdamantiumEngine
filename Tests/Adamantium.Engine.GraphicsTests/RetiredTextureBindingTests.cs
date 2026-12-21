using System;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Vulkan;
using Adamantium.Imaging;
using Adamantium.Vulkan.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>
/// A texture handed over to be freed is freed once the frames in flight at hand-over are done - not the frames recorded
/// after it. A frame recorded from a scene built before the hand-over still names it: it reads the stand-in, never the
/// texture's own slot, which goes with the texture while that frame may still read it.
/// </summary>
[TestFixture]
public class RetiredTextureBindingTests
{
    [Test]
    public void ATextureBoundBefore_BindsTheStandIn_OnceRetired() =>
        WithEachModel(main =>
        {
            var manager = main.DescriptorManager;
            var texture = main.ResourceLoaderDevice.CreateTexture(Description(), new byte[4]);
            var own = manager.TextureIndex(texture);

            main.RetireResource((IDisposable)texture);

            Assert.Multiple(() =>
            {
                Assert.That(own, Is.Not.EqualTo(manager.FallbackTextureIndex));
                Assert.That(((GraphicsResource)texture).IsRetired, Is.True);
                Assert.That(manager.TextureIndex(texture), Is.EqualTo(manager.FallbackTextureIndex));
            });
        });

    [Test]
    public void ADisposedTexture_BindsTheStandIn() =>
        WithEachModel(main =>
        {
            var manager = main.DescriptorManager;
            var texture = main.ResourceLoaderDevice.CreateTexture(Description(), new byte[4]);

            ((IDisposable)texture).Dispose();

            Assert.That(manager.TextureIndex(texture), Is.EqualTo(manager.FallbackTextureIndex));
        });

    [Test]
    public void ATextureNotRetired_KeepsItsOwnSlot() =>
        WithEachModel(main =>
        {
            var manager = main.DescriptorManager;
            var texture = main.ResourceLoaderDevice.CreateTexture(Description(), new byte[4]);
            try
            {
                Assert.Multiple(() =>
                {
                    Assert.That(((GraphicsResource)texture).IsRetired, Is.False);
                    Assert.That(manager.TextureIndex(texture), Is.Not.EqualTo(manager.FallbackTextureIndex));
                });
            }
            finally
            {
                ((IDisposable)texture).Dispose();
            }
        });

    private static void WithEachModel(Action<MainGraphicsDevice> check)
    {
        System.Collections.Generic.List<DescriptorModel> ran = [];
        foreach (var model in (DescriptorModel[])[DescriptorModel.Sets, DescriptorModel.Heap])
        {
            var settings = GraphicsSettings.CreateDefault();
            settings.DescriptorModel = model;
            MainGraphicsDevice main;
            try
            {
                main = MainGraphicsDevice.Create(new GraphicsDeviceFactory(), settings, $"Retired{model}", false);
            }
            catch (ExtensionNotSupportedException) when (model == DescriptorModel.Heap)
            {
                continue;
            }

            try
            {
                Assert.That(main.DescriptorManager is IDescriptorHeapManager, Is.EqualTo(model == DescriptorModel.Heap),
                    $"{model} is the model the device was made with");
                check(main);
                ran.Add(model);
            }
            finally
            {
                main.OnFrameStarted();
                main.Dispose();
            }
        }

        Assert.That(ran, Does.Contain(DescriptorModel.Sets));
        TestContext.Out.WriteLine($"Checked on: {string.Join(", ", ran)}");
    }

    private static TextureDescription Description() => new()
    {
        Width = 1,
        Height = 1,
        Depth = 1,
        ArrayLayers = 1,
        MipLevels = 1,
        Samples = MSAALevel.None,
        Format = PixelFormat.R8G8B8A8_UNORM,
        InitialLayout = TextureLayout.Undefined,
        DesiredImageLayout = TextureLayout.ShaderRead,
        ImageAspect = TextureAspects.Color,
        ImageTiling = TextureTiling.Optimal,
        Usage = TextureUsage.Sampled | TextureUsage.CopyDestination,
        Dimension = Adamantium.Imaging.TextureDimension.Texture2D
    };
}
