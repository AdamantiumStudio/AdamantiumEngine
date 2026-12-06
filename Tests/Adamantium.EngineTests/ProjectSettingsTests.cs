using System;
using System.IO;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Physics;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;

namespace Adamantium.EngineTests;

/// <summary>A project's settings written and read back as they were, a project's physics file of before read as the
/// settings with that physics, and a file this engine can't take refused.</summary>
[TestFixture]
public class ProjectSettingsTests
{
    private DirectoryInfo _folder;

    [SetUp]
    public void MakeFolder() => _folder = Directory.CreateTempSubdirectory("adamantium-project-settings-");

    [TearDown]
    public void RemoveFolder() => _folder.Delete(true);

    [Test]
    public void SettingsWritten_AreReadAsTheyWere()
    {
        var path = Path.Combine(_folder.FullName, "Game" + ProjectSettings.Extension);
        var settings = new ProjectSettings
        {
            Physics = new ProjectPhysics { Gravity = new Vector3F(0, 3.71f, 0), StepRate = 240 },
            Graphics = new ProjectGraphics { LensDropsAfterSurfacing = false, LensDropsInRain = true }
        };

        settings.Write(path);
        var back = ProjectSettings.Read(path);

        Assert.Multiple(() =>
        {
            Assert.That(back.Physics.Gravity, Is.EqualTo(settings.Physics.Gravity));
            Assert.That(back.Physics.StepRate, Is.EqualTo(240));
            Assert.That(back.Graphics.LensDropsAfterSurfacing, Is.False);
            Assert.That(back.Graphics.LensDropsInRain, Is.True);
            Assert.That(back.ReadFromPhysicsAlone, Is.False);
        });
    }

    [Test]
    public void AProjectsPhysicsFileOfBefore_IsReadAsTheSettingsWithThatPhysics()
    {
        var path = Path.Combine(_folder.FullName, "Game" + ProjectPhysics.Extension);
        new ProjectPhysics { StepRate = 120, Layers = [new ProjectLayer { Name = "Debris" }] }.Write(path);

        var settings = ProjectSettings.Read(path);

        Assert.Multiple(() =>
        {
            Assert.That(settings.ReadFromPhysicsAlone, Is.True);
            Assert.That(settings.Physics.StepRate, Is.EqualTo(120));
            Assert.That(settings.Physics.Layers.ConvertAll(layer => layer.Name), Is.EqualTo((string[])["Debris"]));
            Assert.That(settings.Graphics.LensDropsAfterSurfacing, Is.True, "graphics as a new project's");
        });
    }

    [Test]
    public void SectionsAFileLacks_AreANewProjects()
    {
        using var stream = new MemoryStream("<ProjectSettings Version=\"1\" />"u8.ToArray());

        var settings = ProjectSettings.Read(stream);

        Assert.Multiple(() =>
        {
            Assert.That(settings.Physics.StepRate, Is.EqualTo(new ProjectPhysics().StepRate));
            Assert.That(settings.Graphics.LensDropsAfterSurfacing, Is.True);
            Assert.That(settings.Graphics.LensDropsInRain, Is.True);
        });
    }

    [Test]
    public void AFileOfALaterVersion_OrNotSettings_IsRefused()
    {
        using var later = new MemoryStream("<ProjectSettings Version=\"99\" />"u8.ToArray());
        using var other = new MemoryStream("<Scene />"u8.ToArray());
        using var broken = new MemoryStream("<ProjectSettings"u8.ToArray());

        Assert.Throws<PhysicsFileException>(() => ProjectSettings.Read(later));
        Assert.Throws<PhysicsFileException>(() => ProjectSettings.Read(other));
        Assert.Throws<PhysicsFileException>(() => ProjectSettings.Read(broken));
    }

    [Test]
    public void SettingsNoReadWouldTake_AreNotWritten()
    {
        var path = Path.Combine(_folder.FullName, "Bad" + ProjectSettings.Extension);

        Assert.Throws<InvalidOperationException>(() =>
            new ProjectSettings { Physics = new ProjectPhysics { StepRate = 0 } }.Write(path));
        Assert.That(File.Exists(path), Is.False);
    }

    [Test]
    public void AWorldsGraphics_AreOneAndANewProjectsUntilCopied()
    {
        var world = new EntityWorld(new AdamantiumDependencyContainer(), new Satellites());

        var graphics = ProjectGraphics.Of(world);
        graphics.CopyFrom(new ProjectGraphics { LensDropsAfterSurfacing = false, LensDropsInRain = false });

        Assert.Multiple(() =>
        {
            Assert.That(ProjectGraphics.Of(world), Is.SameAs(graphics));
            Assert.That(graphics.LensDropsAfterSurfacing, Is.False);
            Assert.That(graphics.LensDropsInRain, Is.False);
        });
    }
}
