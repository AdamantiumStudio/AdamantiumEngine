using Adamantium.Core;
using Adamantium.Core.DependencyInjection;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.Engine.EntityServices;
using Adamantium.Engine.Managers;
using Adamantium.Engine.Rendering;
using Adamantium.Engine.Templates;
using Adamantium.Engine.Templates.Lights;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.Models;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using NUnit.Framework;
using CameraProjectionType = Adamantium.ECS.Components.CameraProjectionType;
using TextureDimension = Adamantium.Imaging.TextureDimension;

namespace Adamantium.Engine.MetalTests;

/// <summary>A scene drawn by mesh shaders is the scene drawn by its vertices: nothing seen is left out.</summary>
[TestFixture]
public class MeshletSceneTests
{
    private const uint Size = 384;
    private const int Frames = 4;
    // In 8-bit levels: the see-through layers are summed in floats, in any order.
    private const int AlikeWithin = 1;

    private Universe _universe;
    private OffscreenOutput _output;
    private PassNotingProcessor _processor;
    private GraphicsDeviceService _deviceService;

    [SetUp]
    public void MakeUniverse()
    {
        // Ignored here where there is no Metal 4.
        Cards.OpenMetal().Dispose();
        _deviceService = new GraphicsDeviceService(GraphicsDeviceFactory.Create().WithMetalBackend().Build(), false,
            GraphicsSettings.CreateDefault());
        ((IGraphicsDeviceService)_deviceService).CreateMainDevice("Meshlets");
        var container = new AdamantiumDependencyContainer();
        var registry = (IContainerRegistry)container;
        var host = new HeadlessPlatform();
        registry.RegisterInstance<IOutputFactory>(host);
        registry.RegisterInstance<IWindowingPlatform>(host);
        _universe = new Universe(UniverseMode.Slave, false, container, _deviceService);
        _universe.InitializeUniverse();
        _universe.FrameMode = FrameMode.Continuous;
        _universe.EntityWorld.CreateService<TransformService>(_universe.EntityWorld);
        _output = new OffscreenOutput(Size, Size);
        _universe.AddOutput(_output);
        RunFrame();
        _processor = new PassNotingProcessor();
        _universe.CreateRenderService<RenderingService>(_output).AttachProcessor(_processor);
    }

    [TearDown]
    public void ShutDown()
    {
        _universe?.ShutDown();
        _deviceService?.Dispose();
    }

    [Test]
    public void AreOff_UnlessAskedFor()
    {
        Add(new TorusShape(), new Material());
        Draw(new WorldPosition(0, 0, -4), WorldPosition.Zero);

        Assert.That(_processor.UsesMeshShaders, Is.False);
        Assert.That(_processor.LastOpaquePass, Does.Not.Contain("Meshlet"));
    }

    // Each side culled, as it stands, mirrored, and stretched: what is left out is only what the card would turn away.
    [Test]
    public void AMesh_LooksTheSame_WhicheverOfItsFacesAreDrawn(
        [Values(MaterialFaces.Front, MaterialFaces.Back, MaterialFaces.Both)] MaterialFaces faces,
        [Values(LightingModel.BlinnPhong, LightingModel.PBR)] LightingModel lighting)
    {
        var scales = new[]
        {
            new Vector3<float>(1, 1, 1), new Vector3<float>(-1, 1, 1), new Vector3<float>(0.2f, 1.5f, 1),
            new Vector3<float>(1, -0.3f, 2)
        };
        for (var index = 0; index < scales.Length; index++)
        {
            var torus = Add(new TorusShape { Tessellation = 48 }, new Material { Faces = faces, Lighting = lighting });
            torus.Transform.Position = new WorldPosition(index % 2 * 2 - 1, index / 2 * 2 - 1, 0);
            torus.Transform.Rotation =
                Quaternion.CreateFromAxisAngle<float>(new Vector3<float>(1, 0, 0), 1).As<double>();
            torus.Transform.ScaleFactor = scales[index];
        }

        AssertLooksTheSame(new WorldPosition(0.7, -1.3, -4), WorldPosition.Zero, $"meshlets-{faces}-{lighting}");
    }

    // What is laid over a surface by its texture places and, physically lit, its tangents.
    [Test]
    public void ATexturedMesh_LooksTheSame(
        [Values(LightingModel.BlinnPhong, LightingModel.PBR)] LightingModel lighting,
        [Values(AlphaMode.Opaque, AlphaMode.Mask, AlphaMode.Blend)] AlphaMode alphaMode)
    {
        using var picture = MakeTexture((column, row) =>
            new Color(30 * column, 30 * row, 90, (column + row) % 2 == 0 ? 255 : 60));
        using var bumps = MakeTexture((column, row) => new Color(60 + 20 * column, 60 + 20 * row, 220, 255));
        var material = new Material { Faces = MaterialFaces.Front, Lighting = lighting, AlphaMode = alphaMode };
        var torus = Add(new TorusShape { Tessellation = 48 }, material);
        torus.Transform.Rotation = Quaternion.CreateFromAxisAngle<float>(new Vector3<float>(1, 0, 0), 1).As<double>();
        if (alphaMode == AlphaMode.Blend)
        {
            // To be seen through it, and drawn as a solid mesh is.
            Add(new CubeShape(), new Material { Faces = MaterialFaces.Front });
        }

        var plain = Draw(new WorldPosition(0.7, -1.3, -2), WorldPosition.Zero);
        material.Texture = picture;
        material.NormalTexture = bumps;
        Assert.That(Draw(new WorldPosition(0.7, -1.3, -2), WorldPosition.Zero), Is.Not.EqualTo(plain));

        AssertLooksTheSame(new WorldPosition(0.7, -1.3, -2), WorldPosition.Zero,
            $"meshlets-textured-{lighting}-{alphaMode}");
    }

    // As large as a planet: some of what is reckoned of the eye does not fit a float, and nothing seen is lost by it.
    [Test]
    public void AMeshAsLargeAsAPlanet_LooksTheSame()
    {
        const float radius = 6.4e6f;
        var ball = Add(new SphereShape { Tessellation = 48 }, new Material { Faces = MaterialFaces.Front });
        ball.Transform.SetScaleFactor(radius);
        _output.Camera.ZFar = 1e10f;

        AssertLooksTheSame(new WorldPosition(radius, -2 * radius, -3 * radius), WorldPosition.Zero, "meshlets-planet");
    }

    // A plane aslant, whose middle lies off the middle of its box, seen from between the two.
    [TestCase(1)]
    [TestCase(1e7f)]
    public void APlaneAslant_LooksTheSame(float scale)
    {
        var mesh = new Mesh()
            .SetPoints([Vector3<double>.UnitX, Vector3<double>.UnitY, Vector3<double>.UnitZ])
            .SetIndices([0, 1, 2]);
        foreach (var turnedOver in new[] { false, true })
        {
            var plane = new Entity(null, "Plane");
            plane.AddComponent(new MeshData { Mesh = turnedOver ? mesh.Clone().ReverseWinding() : mesh });
            plane.AddComponent(new Material { Faces = MaterialFaces.Front });
            plane.Transform.SetScaleFactor(scale);
            _universe.EntityWorld.EntityManager.AddEntity(plane, _universe.EntityWorld.MainScene);
        }

        var eye = 0.4 * scale;
        _output.Camera.ZFar = 1e10f;

        AssertLooksTheSame(new WorldPosition(eye, eye, eye), WorldPosition.Zero, $"meshlets-aslant-{scale}");
    }

    // The mesh of a shape changed between two frames is drawn by its new meshlets.
    [Test]
    public void AMeshChanged_LooksTheSame()
    {
        var shape = new TorusShape { Tessellation = 16 };
        Add(shape, new Material { Faces = MaterialFaces.Front });
        _processor.UsesMeshShaders = true;
        var before = Draw(new WorldPosition(0, -3, -3), WorldPosition.Zero);
        Assert.That(_processor.LastOpaquePass, Does.Contain("Meshlet"));
        shape.Tessellation = 40;
        Assert.That(Draw(new WorldPosition(0, -3, -3), WorldPosition.Zero), Is.Not.EqualTo(before));
        _processor.UsesMeshShaders = false;

        AssertLooksTheSame(new WorldPosition(0, -3, -3), WorldPosition.Zero, "meshlets-changed");
    }

    // Cut by the edges of the view and by the eye itself, inside a ball seen out of: its faces are turned away.
    [Test]
    public void WhatTheViewCuts_LooksTheSame()
    {
        for (var index = 0; index < 18; index++)
        {
            var ball = Add(new SphereShape { Tessellation = 32 }, new Material { Faces = MaterialFaces.Front });
            ball.Transform.Position =
                new WorldPosition(index % 3 * 1.2 - 1.2, index / 3 % 3 * 1.2 - 1.2, index / 9 * 2);
        }

        AssertLooksTheSame(new WorldPosition(0.1, 0.2, -0.1), new WorldPosition(0.5, 0, 2), "meshlets-cut");
    }

    [Test]
    public void AFlatView_LooksTheSame()
    {
        for (var index = 0; index < 6; index++)
        {
            var ring = Add(new TorusShape { Tessellation = 48 }, new Material { Faces = MaterialFaces.Front });
            ring.Transform.Position = new WorldPosition(index % 3 * 1.4 - 1.4, index / 3 * 1.4 - 0.7, index);
            ring.Transform.Rotation =
                Quaternion.CreateFromAxisAngle<float>(new Vector3<float>(1, 0, 0), index).As<double>();
        }

        _output.Camera.ShowProjectionAtOnce(CameraProjectionType.Ortho, new Vector2<float>(70, 70));

        AssertLooksTheSame(new WorldPosition(3, -4, -6), WorldPosition.Zero, "meshlets-flat");
    }

    // Many copies in one draw, some see-through or masked, each its own color. Of two triangles at one depth the later
    // drawn is seen, and meshlets change the order: with this many, small as they are, it shows in a pixel.
    [Test]
    public void ManyCopies_SomeSeeThrough_LookTheSame()
    {
        for (var index = 0; index < 300; index++)
        {
            var ball = Add(new SphereShape { Tessellation = 24 }, new Material
            {
                Faces = MaterialFaces.Front,
                AlphaMode = (AlphaMode)(index % 3),
                DiffuseColor = new Vector4<float>(index % 5 / 4f, index % 7 / 6f, index % 11 / 10f, 0.6f)
            });
            ball.Transform.Position = new WorldPosition(index % 20 - 10, index / 20 % 5 - 2, index / 100 * 2);
        }

        AssertLooksTheSame(new WorldPosition(2, -3, -9), WorldPosition.Zero, "meshlets-copies", mostApart: 4);
    }

    // The mesh shader gives the colors: what vertices draw keeps its own look, all of it with mesh shaders off.
    [Test]
    public void TheMeshletsView_ColorsWhatMeshShadersDraw_AndNothingElse()
    {
        var gray = new Vector4<float>(0.5f, 0.5f, 0.5f, 1);
        Add(new SphereShape { Tessellation = 48 }, new Material { DiffuseColor = gray }).Transform.Position =
            new WorldPosition(-1, 0, 0);
        var shaded = Add(new SphereShape { Tessellation = 48 }, new Material { DiffuseColor = gray });
        shaded.Transform.Position = new WorldPosition(1, 0, 0);
        shaded.AddComponent(new EditorDisplay { Display = EntityDisplay.Shaded });
        _processor.FollowsEditorDisplay = true;
        AddSun();
        var eye = new WorldPosition(0, 0, -4);
        var plain = Draw(eye, WorldPosition.Zero);
        _processor.Display = ViewDisplay.Meshlets;
        Assert.That(Draw(eye, WorldPosition.Zero), Is.EqualTo(plain), "mesh shaders are off");

        _processor.UsesMeshShaders = true;
        var colored = Draw(eye, WorldPosition.Zero, "meshlets-view.png");

        var halves = new[] { new HashSet<uint>(), new HashSet<uint>() };
        for (var at = 0; at < colored.Length; at += 4)
        {
            var (least, most) = (Math.Min(colored[at], Math.Min(colored[at + 1], colored[at + 2])),
                Math.Max(colored[at], Math.Max(colored[at + 1], colored[at + 2])));
            if (most - least > 20)
            {
                halves[at / 4 % Size < Size / 2 ? 0 : 1].Add(BitConverter.ToUInt32(colored, at));
            }
        }

        Assert.That(halves[0], Has.Count.GreaterThan(20), "the ball drawn as the view is");
        Assert.That(halves[1], Is.Empty, "the ball with a look of its own");
    }

    // With no face left out and all of it in view every meshlet is drawn; turned away, some are not; behind, none is.
    [Test]
    public void TheMeshletsDrawn_AreCounted()
    {
        const int copies = 3;
        var material = new Material { Faces = MaterialFaces.Both };
        var seeThrough = new Material
        {
            Faces = MaterialFaces.Both, AlphaMode = AlphaMode.Blend, DiffuseColor = new Vector4<float>(1, 1, 1, 0.5f)
        };
        var shape = new SphereShape { Tessellation = 48 };
        var meshlets = 0;
        for (var copy = 0; copy < copies; copy++)
        {
            var ball = Add(shape, copy == 0 ? seeThrough : material);
            ball.Transform.Position = new WorldPosition(copy - 1, 0, 0);
            meshlets += ball.GetComponent<MeshData>().Mesh.GetMeshlets().Meshlets.Length;
        }

        var eye = new WorldPosition(0, 0, -6);
        _processor.UsesMeshShaders = true;
        Draw(eye, WorldPosition.Zero);
        Assert.That(_processor.MeshletCounts, Is.EqualTo(default(MeshletCounts)), "nobody asked to count");

        _processor.CountsMeshlets = true;
        Draw(eye, WorldPosition.Zero);
        var whole = _processor.MeshletCounts;
        Assert.That(whole.Tested, Is.EqualTo(meshlets), "each once, though drawn into the depth first");
        Assert.That(whole.Drawn, Is.EqualTo(whole.Tested));

        // The one frame a still scene is drawn after a change is enough.
        material.Faces = MaterialFaces.Front;
        seeThrough.Faces = MaterialFaces.Front;
        RunFrame();
        _output.ReadFrame().Dispose();
        var front = _processor.MeshletCounts;
        Assert.That(front.Tested, Is.EqualTo(whole.Tested));
        Assert.That(front.Drawn, Is.InRange(whole.Tested / 4, whole.Tested * 3 / 4));

        Draw(eye, new WorldPosition(0, 0, -12));
        Assert.That(_processor.MeshletCounts, Is.EqualTo(default(MeshletCounts)), "all behind the eye");

        Draw(eye, WorldPosition.Zero);
        Assert.That(_processor.MeshletCounts, Is.EqualTo(front));
        _processor.UsesMeshShaders = false;
        Draw(eye, WorldPosition.Zero);
        Assert.That(_processor.MeshletCounts, Is.EqualTo(default(MeshletCounts)), "mesh shaders are off");
    }

    // An output taken away goes with its device before the processor hears of it, and a view may still ask.
    [Test]
    public void TheMeshletCounts_CanBeRead_OnceTheirDeviceIsGone()
    {
        Add(new SphereShape(), new Material());
        _processor.UsesMeshShaders = true;
        _processor.CountsMeshlets = true;
        Draw(new WorldPosition(0, 0, -4), WorldPosition.Zero);
        var last = _processor.MeshletCounts;
        Assert.That(last.Drawn, Is.Positive);

        _output.GraphicsDevice.Dispose();

        Assert.That(_processor.MeshletCounts, Is.EqualTo(last));
    }

    private Texture MakeTexture(Func<int, int, Color> colorAt)
    {
        const int side = 8;
        var texels = new byte[side * side * 4];
        for (var texel = 0; texel < side * side; texel++)
        {
            var color = colorAt(texel % side, texel / side);
            texels[4 * texel] = color.R;
            texels[4 * texel + 1] = color.G;
            texels[4 * texel + 2] = color.B;
            texels[4 * texel + 3] = color.A;
        }

        return Texture.CreateFrom(_output.GraphicsDevice, new TextureDescription
        {
            Width = side, Height = side, Depth = 1, MipLevels = 1, ArrayLayers = 1, Samples = MSAALevel.None,
            Format = PixelFormat.R8G8B8A8_UNORM, InitialLayout = TextureLayout.Undefined,
            DesiredImageLayout = TextureLayout.ShaderRead, ImageAspect = TextureAspects.Color,
            ImageTiling = TextureTiling.Optimal, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination,
            Dimension = TextureDimension.Texture2D
        }, texels);
    }

    private Entity Add(ProceduralShape shape, Material material)
    {
        var entity = new ShapeTemplate(shape).Build(new Entity(null, shape.GetType().Name));
        entity.AddComponent(material);
        _universe.EntityWorld.EntityManager.AddEntity(entity, _universe.EntityWorld.MainScene);
        return entity;
    }

    private void AddSun()
    {
        var scene = _universe.EntityWorld.MainScene;
        var lights = new LightManager(_universe, scene);
        scene.Satellites.Add(lights);
        var sun = new LightTemplate().BuildEntity(null, "Sun", LightType.Directional);
        var downward = float.DegreesToRadians(150);
        sun.Transform.Rotation =
            Quaternion.CreateFromAxisAngle<float>(new Vector3<float>(1, 0, 0), downward).As<double>();
        lights.AddLight(sun);
    }

    private void AssertLooksTheSame(WorldPosition eye, WorldPosition target, string savedAs, int mostApart = 0)
    {
        AddSun();
        var byVertices = Draw(eye, target, savedAs + "-vertices.png");
        Assert.That(_processor.LastOpaquePass, Does.Not.Contain("Meshlet"));
        _processor.UsesMeshShaders = true;
        var byMeshlets = Draw(eye, target, savedAs + "-meshlets.png");
        Assert.That(_processor.LastOpaquePass, Does.Contain("Meshlet"));

        var background = byVertices.AsSpan(0, 4).ToArray();
        var covered = 0;
        var apart = 0;
        for (var at = 0; at < byVertices.Length; at += 4)
        {
            covered += byVertices.AsSpan(at, 4).SequenceEqual(background) ? 0 : 1;
            for (var channel = 0; channel < 4; channel++)
            {
                if (Math.Abs(byVertices[at + channel] - byMeshlets[at + channel]) > AlikeWithin)
                {
                    apart++;
                    break;
                }
            }
        }

        Assert.That(covered, Is.GreaterThan(Size * Size / 20), "something is drawn");
        Assert.That(apart, Is.LessThanOrEqualTo(mostApart), "the pixels that differ");
    }

    private byte[] Draw(WorldPosition eye, WorldPosition target, string savedAs = "meshlets.png")
    {
        _output.Camera.Owner.Transform.Position = eye;
        _output.Camera.SetFreeLookAt(target);
        for (var frame = 0; frame < Frames; frame++)
        {
            RunFrame();
        }

        using var stream = new MemoryStream();
        _output.ReadFrame().Save(stream, ImageFileType.Png);
        File.WriteAllBytes(Path.Combine(TestContext.CurrentContext.WorkDirectory, savedAs), stream.ToArray());
        stream.Position = 0;
        return BitmapLoader.Load(stream).GetRawPixels(0);
    }

    private void RunFrame()
    {
        _output.Camera?.Update(default);
        _universe.RunOnce(default(AppTime));
        _universe.Submit();
    }
}
