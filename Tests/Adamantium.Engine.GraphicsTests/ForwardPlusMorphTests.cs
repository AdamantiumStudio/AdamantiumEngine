extern alias engine;
using System.IO;
using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Image = Adamantium.Imaging.Image;
using NUnit.Framework;
using engine::Adamantium.Engine.EntityServices;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A morphing mesh drawn by the Forward+ pass, near the eye - nearer than it starts morphing: its vertices stay
/// where they are, but those marked as on an edge meeting a coarser neighbour (<see cref="MeshData.CoarserEdges"/>) move
/// all the way; far from it, those marked as on an edge meeting finer neighbours (<see cref="MeshData.FinerEdges"/>) stay.
/// </summary>
[TestFixture]
public class ForwardPlusMorphTests
{
    private const uint Size = 64;
    private const int Frames = 4;
    // The square's right edge, as a bit.
    private const int RightEdge = 2;
    private const int LeftEdge = 1;

    private Universe _universe;
    private OffscreenOutput _output;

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
        rendering.AttachProcessor(new ForwardPlusRenderingProcessor { Ambient = Vector3F.One });
        var eye = _output.Camera;
        eye.Owner.Transform.Position = new WorldPosition(0, 0, -6);
        eye.SetFreeLookAt(WorldPosition.Zero);
    }

    [TearDown]
    public void ShutDown()
    {
        _universe.ShutDown();
        GpuFixture.ReleaseRenderDevices();
    }

    // The square reaches from its left to the middle; its right edge's move would take it on past the middle. Near the eye
    // it stays - unless its right edge meets a coarser neighbour; the left edge marked so moves nothing of the right.
    [TestCase(0, false)]
    [TestCase(LeftEdge, false)]
    [TestCase(RightEdge, true)]
    [TestCase(LeftEdge | RightEdge, true)]
    public void AnEdgeMeetingACoarserNeighbour_MovesAllTheWay_NearTheEye(int coarserEdges, bool covered)
    {
        var square = new Entity(null, "Square");
        square.AddComponent(new MeshData { Mesh = Square(), MorphStart = 100, MorphEnd = 200, CoarserEdges = coarserEdges });
        square.AddComponent(new Material { DiffuseColor = new Vector4F(1, 0, 0, 1) });
        _universe.EntityWorld.EntityManager.AddEntity(square, _universe.EntityWorld.MainScene);

        for (var frame = 0; frame < Frames; frame++)
            RunFrame();

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-morph-{coarserEdges}.png");
        // A little right of the middle, and as far left: the square at rest covers only the left one.
        var right = ((int)Size / 2 * (int)Size + (int)Size / 2 + 6) * 4;
        var left = ((int)Size / 2 * (int)Size + (int)Size / 2 - 6) * 4;

        Assert.Multiple(() =>
        {
            Assert.That(pixels[left], Is.GreaterThan(200), "the square at rest");
            Assert.That(pixels[right] > 200, Is.EqualTo(covered), "the square moved past the middle");
        });
    }

    // Past where it has morphed all the way, the square's right edge has moved past the middle - unless it meets finer
    // neighbours, whose edges lie on it where it stands; the left edge marked so holds nothing of the right.
    [TestCase(0, true)]
    [TestCase(LeftEdge, true)]
    [TestCase(RightEdge, false)]
    [TestCase(LeftEdge | RightEdge, false)]
    public void AnEdgeMeetingFinerNeighbours_StaysWhere_ItStands_FarFromTheEye(int finerEdges, bool covered)
    {
        var square = new Entity(null, "Square");
        square.AddComponent(new MeshData { Mesh = Square(), MorphStart = 1, MorphEnd = 2, FinerEdges = finerEdges });
        square.AddComponent(new Material { DiffuseColor = new Vector4F(1, 0, 0, 1) });
        _universe.EntityWorld.EntityManager.AddEntity(square, _universe.EntityWorld.MainScene);

        for (var frame = 0; frame < Frames; frame++)
            RunFrame();

        var pixels = Pixels(_output.ReadFrame(), $"forward-plus-morph-finer-{finerEdges}.png");
        var right = ((int)Size / 2 * (int)Size + (int)Size / 2 + 6) * 4;
        var left = ((int)Size / 2 * (int)Size + (int)Size / 2 - 6) * 4;

        Assert.Multiple(() =>
        {
            Assert.That(pixels[left], Is.GreaterThan(200), "the square at rest");
            Assert.That(pixels[right] > 200, Is.EqualTo(covered), "the square moved past the middle");
        });
    }

    // From x = -2 to 0, its right edge moving by 2 to x = 2; both ways round, so it shows from either side. Each vertex's
    // move in its second texture coordinates and the third's x, the edges it is on in the third's y.
    private static Mesh Square()
    {
        Vector3<double>[] points = [new(-2, -2, 0), new(0, -2, 0), new(-2, 2, 0), new(0, 2, 0)];
        Vector3F[] normals = [new(0, 0, -1), new(0, 0, -1), new(0, 0, -1), new(0, 0, -1)];
        Vector2F[] uvs = [new(0, 0), new(1, 0), new(0, 1), new(1, 1)];
        Vector2F[] moves = [new(0, 0), new(2, 0), new(0, 0), new(2, 0)];
        Vector2F[] edges = [new(0, LeftEdge), new(0, RightEdge), new(0, LeftEdge), new(0, RightEdge)];
        return new Mesh()
            .SetPoints(points)
            .SetNormals(normals)
            .SetUVs(0, uvs)
            .SetUVs(1, moves)
            .SetUVs(2, edges)
            .SetIndices([0, 2, 1, 1, 2, 3, 0, 1, 2, 1, 3, 2]);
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
