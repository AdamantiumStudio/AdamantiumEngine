using System.IO;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics;
using Adamantium.Imaging;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>Textures that died with their device, on a model that was not in the world when the device changed: loaded
/// again as it comes in, whenever that is.</summary>
[TestFixture]
public class LostTexturesReloadTests
{
    private string path;
    private Universe universe;

    [SetUp]
    public void Build()
    {
        path = Path.Combine(TestContext.CurrentContext.WorkDirectory, "lost-texture.png");
        using (var source = Image.New2D(4, 4, SurfaceFormat.R8G8B8A8.UNorm))
        {
            source.Save(path, ImageFileType.Png);
        }

        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        universe = new Universe(UniverseMode.Slave, false, container, new SharedDeviceService());
        universe.InitializeUniverse();
    }

    [TearDown]
    public void Release()
    {
        universe.ShutDown();
        File.Delete(path);
        GpuFixture.ReleaseRenderDevices();
    }

    [Test]
    public void OnAModelThatWaitedToComeIn_ItIsLoadedAgain()
    {
        var material = ModelWithALostTexture(out var model);
        universe.EntityWorld.EntityManager.AddEntity(model);

        RunTwoFrames();

        Assert.That(material.Texture, Is.Not.Null);
        Assert.That(material.Texture.IsDisposed, Is.False);
    }

    // A part of a model, not its root, wears the material.
    [Test]
    public void OnAPartOfAModelThatCameLater_ItIsLoadedAgain()
    {
        RunTwoFrames();
        var material = ModelWithALostTexture(out var part);
        var model = new Entity(null, "Model");
        part.Owner = model;
        universe.EntityWorld.EntityManager.AddEntity(model);

        RunTwoFrames();

        Assert.That(material.Texture, Is.Not.Null);
        Assert.That(material.Texture.IsDisposed, Is.False);
    }

    [Test]
    public void ATextureThatLives_StaysTheSame()
    {
        var model = new Entity(null, "Model");
        var texture = universe.Assets.Load<Texture>(path, MaterialTexture.Albedo.LoadOptions());
        var material = new Material { TexturePath = path, Texture = texture };
        model.AddComponent(material);
        universe.EntityWorld.EntityManager.AddEntity(model);

        RunTwoFrames();

        Assert.That(material.Texture, Is.SameAs(texture));
    }

    // As the old device leaves one: the texture gone, the path it came from still there.
    private Material ModelWithALostTexture(out Entity model)
    {
        var texture = universe.Assets.Load<Texture>(path, MaterialTexture.Albedo.LoadOptions());
        var material = new Material { TexturePath = path, Texture = texture };
        model = new Entity(null, "Model");
        model.AddComponent(material);
        texture.Dispose();
        return material;
    }

    private void RunTwoFrames()
    {
        for (var frame = 0; frame < 2; frame++)
        {
            universe.RunOnce(default(AppTime));
            universe.Submit();
        }
    }
}
