extern alias engine;
using System;
using System.Collections.Generic;
using System.IO;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>The wireframe the Forward+ pass draws, alone or over the shading, of a mesh that bends with its joints: it
/// goes where the joints carry the mesh, as the shading does.</summary>
[TestFixture]
public class ForwardPlusWireframeTests
{
    private const uint Size = 256;
    private const int Frames = 4;
    // A pixel brighter than this, its three channels summed, is the wire's: the background is black and a surface lit by
    // the ambient light alone is far darker.
    private const int WireBrightness = 200;
    private const double Carried = 3;

    private Universe _universe;
    private OffscreenOutput _output;
    private ForwardPlusRenderingProcessor _processor;

    [SetUp]
    public void MakeUniverse()
    {
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        _universe = new Universe(UniverseMode.Slave, false, container, new SharedDeviceService());
        _universe.InitializeUniverse();
        _universe.FrameMode = FrameMode.Continuous;
        _universe.EntityWorld.CreateService<TransformService>(_universe.EntityWorld);
        _output = new OffscreenOutput(Size, Size);
        _universe.AddOutput(_output);
        RunFrame();
        var rendering = _universe.CreateRenderService<RenderingService>(_output);
        _processor = new ForwardPlusRenderingProcessor();
        rendering.AttachProcessor(_processor);
    }

    [TearDown]
    public void ShutDown()
    {
        _universe.ShutDown();
        GpuFixture.ReleaseRenderDevices();
    }

    // The arms of a robot and whole characters stayed shaded in a wireframe view: the wire was drawn by passes that do not
    // bend a mesh, so a skinned one was left out of it.
    [TestCase(ViewDisplay.Wireframe)]
    [TestCase(ViewDisplay.ShadedWireframe)]
    public void ASkinnedMesh_HasItsWire_WhereItsJointCarriedIt(ViewDisplay display)
    {
        _processor.Display = display;
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -10);
        eye.SetFreeLookAt(WorldPosition.Zero);
        AddCarriedTriangle();
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), $"skinned-wire-{display}.png");
        var camera = _output.Camera;
        var whereCarried = WirePixels(pixels, camera, new WorldPosition(Carried, 0, 0));
        var whereBound = WirePixels(pixels, camera, WorldPosition.Zero);

        Assert.Multiple(() =>
        {
            Assert.That(whereCarried, Is.GreaterThan(20), "the wire, where the joint carried the mesh");
            Assert.That(whereBound, Is.Zero, "no wire where the mesh stood unbent");
        });
    }

    // On a card that draws no triangle as its edges - every Mac's - a wireframe came out as the whole surface filled.
    [TestCase(ViewDisplay.Wireframe, 8)]
    [TestCase(ViewDisplay.ShadedWireframe, 8)]
    // From just above it, where a line and the surface under it are the hardest to tell apart by their depth.
    [TestCase(ViewDisplay.ShadedWireframe, 0.6)]
    public void AMeshsWire_IsItsEdges(ViewDisplay display, double above)
    {
        const int across = 8;
        _processor.Display = display;
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, -above, -9);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var points = new Vector3<double>[(across + 1) * (across + 1)];
        for (var at = 0; at < points.Length; at++)
            points[at] = new Vector3<double>(at % (across + 1) - across / 2, 0, at / (across + 1) - across / 2);
        var indices = new List<int>();
        for (var at = 0; at < points.Length - across - 1; at++)
        {
            if (at % (across + 1) != across)
                indices.AddRange([at, at + 1, at + across + 1, at + 1, at + across + 2, at + across + 1]);
        }

        var grid = new Entity(null, "Grid");
        grid.AddComponent(new MeshData { Mesh = new Mesh().SetPoints(points).SetIndices(indices.ToArray()) });
        grid.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(grid, _universe.EntityWorld.MainScene);
        for (var frame = 0; frame < Frames; frame++)
            RunFrame();

        var pixels = Pixels(_output.ReadFrame(), $"wire-{display}-{above}.png");
        var (onEdges, seen, inside, filled) = (0, 0, 0, 0);
        for (var row = 0; row < across; row++)
        for (var column = 0; column < across * 10; column++)
        {
            // Along each edge between two rows of squares, and through the triangles between it and the next.
            var x = (column + 0.5) / 10 - across / 2.0;
            onEdges++;
            if (IsWireNear(pixels, new WorldPosition(x, 0, row - across / 2.0), 1))
                seen++;
            if (column % 10 != 2)
                continue;

            inside++;
            if (IsWireNear(pixels, new WorldPosition(x, 0, row - across / 2.0 + 0.3), 0))
                filled++;
        }

        TestContext.Out.WriteLine($"{seen} of {onEdges} places on an edge, {filled} of {inside} inside a triangle");
        Assert.Multiple(() =>
        {
            Assert.That(seen, Is.GreaterThan(onEdges * 0.97), "places on its edges the wire is seen at");
            if (above > 1)
                Assert.That(filled, Is.LessThan(inside * 0.1), "places inside its triangles the wire fills");
        });
    }

    // Whether the wire is drawn within so many pixels of a point.
    private bool IsWireNear(byte[] pixels, WorldPosition point, int within)
    {
        var pixel = PixelOf(_output.Camera, point);
        for (var row = Math.Max(0, pixel.Y - within); row <= Math.Min((int)Size - 1, pixel.Y + within); row++)
        for (var column = Math.Max(0, pixel.X - within); column <= Math.Min((int)Size - 1, pixel.X + within); column++)
        {
            var at = (row * (int)Size + column) * 4;
            if (pixels[at] + pixels[at + 1] + pixels[at + 2] > WireBrightness)
                return true;
        }

        return false;
    }

    // A shape given no collider vanished: the pass skipped any entity without one. Colliders are for the physics only.
    [Test]
    public void AMeshWithNoCollider_IsDrawn()
    {
        // Shaded only, so every lit pixel is the surface's.
        _processor.Display = ViewDisplay.Shaded;
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -10);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var plain = new Entity(null, "Plain");
        var mesh = new Mesh(PrimitiveType.TriangleList);
        mesh.SetPoints([new Vector3<double>(-1, 1, 0), new Vector3<double>(1, 1, 0), new Vector3<double>(0, -1, 0)])
            .SetIndices([0, 1, 2]);
        plain.AddComponent(new MeshData { Mesh = mesh });
        plain.AddComponent(new Material());
        _universe.EntityWorld.EntityManager.AddEntity(plain, _universe.EntityWorld.MainScene);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        var pixels = Pixels(_output.ReadFrame(), "no-collider.png");
        var lit = 0;
        for (var start = 0; start + 2 < pixels.Length; start += 4)
        {
            if (pixels[start] + pixels[start + 1] + pixels[start + 2] > 0)
                lit++;
        }

        Assert.Multiple(() =>
        {
            Assert.That(_processor.TrianglesDrawn, Is.EqualTo(1), "the triangle, counted as drawn");
            Assert.That(lit, Is.GreaterThan(100), "its pixels on the black background");
        });
    }

    // An editor shows the collider of what is selected - a group's, under it, too - and none of the rest.
    [Test]
    public void TheCollidersOfWhatIsSelected_AreDrawn()
    {
        _processor.Display = ViewDisplay.Shaded;
        _processor.ShowsSelectedColliders = true;
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -10);
        eye.SetFreeLookAt(WorldPosition.Zero);
        var group = new Entity(null, "Group");
        var part = new Entity(group, "Part");
        var mesh = new Mesh(PrimitiveType.TriangleList);
        mesh.SetPoints([new Vector3<double>(-1, 1, 0), new Vector3<double>(1, 1, 0), new Vector3<double>(0, -1, 0)])
            .SetIndices([0, 1, 2]);
        part.AddComponent(new MeshData { Mesh = mesh });
        part.AddComponent(new Material());
        part.AddComponent(new BoxCollider());
        var other = new Entity(null, "Other");
        other.AddComponent(new MeshData { Mesh = mesh });
        other.AddComponent(new Material());
        var otherCollider = new BoxCollider();
        other.AddComponent(otherCollider);
        var scene = _universe.EntityWorld.MainScene;
        _universe.EntityWorld.EntityManager.AddEntity(group, scene);
        _universe.EntityWorld.EntityManager.AddEntity(other, scene);

        var unselected = CallsAfterFrames();
        scene.Selection.Select([group]);
        var groupSelected = CallsAfterFrames();
        scene.Selection.Select([group, other]);
        otherCollider.IsEnabled = false;
        var otherDisabled = CallsAfterFrames();
        scene.Selection.Select([]);
        var deselected = CallsAfterFrames();
        scene.Selection.Select([group]);
        _processor.ShowsSelectedColliders = false;
        var notAsked = CallsAfterFrames();

        Assert.Multiple(() =>
        {
            Assert.That(groupSelected, Is.EqualTo(unselected + 1), "the part's collider, its group selected - not the other's");
            Assert.That(otherDisabled, Is.EqualTo(groupSelected), "a collider turned off is not drawn, selected or not");
            Assert.That(deselected, Is.EqualTo(unselected), "none, nothing selected");
            Assert.That(notAsked, Is.EqualTo(unselected), "none unless asked");
        });
    }

    private int CallsAfterFrames()
    {
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        return _processor.DrawCalls;
    }

    // A triangle bound whole to one joint, the joint then moved sideways.
    private void AddCarriedTriangle()
    {
        var skinned = new Entity(null, "Skinned");
        var mesh = new Mesh(PrimitiveType.TriangleList);
        mesh.SetPoints([new Vector3<double>(-1, 1, 0), new Vector3<double>(1, 1, 0), new Vector3<double>(0, -1, 0)])
            .SetIndices([0, 1, 2]);
        mesh.SetJointIndices([Vector4F.Zero, Vector4F.Zero, Vector4F.Zero]);
        mesh.SetJointWeights([Vector4F.UnitX, Vector4F.UnitX, Vector4F.UnitX]);
        skinned.AddComponent(new MeshData { Mesh = mesh, RenderMode = MeshRenderMode.Skinned });
        skinned.AddComponent(new Material());
        skinned.AddComponent(new BoxCollider());
        var joint = new Entity(skinned, "Joint");
        var skin = new Skin();
        skin.Joints.Add(joint);
        skin.InverseBindMatrices.Add(Matrix4x4F.Identity);
        skinned.AddComponent(skin);
        _universe.EntityWorld.EntityManager.AddEntity(skinned, _universe.EntityWorld.MainScene);
        joint.Transform.Position = new WorldPosition(Carried, 0, 0);
    }

    // The wire's pixels in the square the triangle stands in, centered on center.
    private static int WirePixels(byte[] pixels, Camera camera, WorldPosition center)
    {
        var low = PixelOf(camera, center + new Vector3<double>(-1.2, -1.2, 0));
        var high = PixelOf(camera, center + new Vector3<double>(1.2, 1.2, 0));
        var count = 0;
        for (var y = Math.Min(low.Y, high.Y); y <= Math.Max(low.Y, high.Y); y++)
        {
            for (var x = Math.Min(low.X, high.X); x <= Math.Max(low.X, high.X); x++)
            {
                var start = (y * (int)Size + x) * 4;
                if (pixels[start] + pixels[start + 1] + pixels[start + 2] > WireBrightness)
                    count++;
            }
        }

        return count;
    }

    // The pixel a point of the world is drawn on.
    private static Vector2<int> PixelOf(Camera camera, WorldPosition point)
    {
        var relative = point.OffsetFrom(camera.WorldPosition);
        var clip = Vector3F.TransformCoordinate(relative, camera.ViewProjectionMatrix);
        var x = Math.Clamp((int)((clip.X * 0.5f + 0.5f) * Size), 0, (int)Size - 1);
        var y = Math.Clamp((int)((clip.Y * 0.5f + 0.5f) * Size), 0, (int)Size - 1);
        return new Vector2<int>(x, y);
    }

    // The input service updates the editor's cameras; this universe has none.
    private void RunFrame()
    {
        _output.Camera?.Update(default);
        _universe.RunOnce(default(AppTime));
        _universe.Submit();
    }

    private static byte[] Pixels(Image picture, string savedAs)
    {
        Assert.That(picture, Is.Not.Null, "the output drew no frame");
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFileType.Png);
        File.WriteAllBytes(Path.Combine(TestContext.CurrentContext.WorkDirectory, savedAs), stream.ToArray());
        stream.Position = 0;
        return BitmapLoader.Load(stream).GetRawPixels(0);
    }
}
