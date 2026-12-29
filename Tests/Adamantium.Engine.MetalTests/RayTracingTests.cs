using System.Runtime.InteropServices;
using Adamantium.EffectsCompiler;
using Adamantium.Engine.Rendering;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Graphics.Core.Vertices;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;
using Buffer = Adamantium.Graphics.Buffer;
using Matrix4x4F = Adamantium.Mathematics.Matrix4x4<float>;
using Vector2F = Adamantium.Mathematics.Vector2<float>;
using Vector3F = Adamantium.Mathematics.Vector3<float>;
using Vector4F = Adamantium.Mathematics.Vector4<float>;

namespace Adamantium.Engine.MetalTests;

/// <summary>What a shader's rays meet in a scene of copies, and what <c>Rays.fxh</c> reads there.</summary>
[TestFixture]
public class RayTracingTests
{
    private const int Side = 16;
    private const float Far = 1e7f;

    private const string Source = """
        #include "Includes/MeshPixel.fxh"
        #include "Includes/Rays.fxh"

        struct Asked { float3 from; float farthest; float3 way; float unused; };
        struct Met { float3 normal; float distance; float4 tangent; float2 uv; uint instance; uint triangle; };

        StructuredBuffer<Asked> Rays;
        RWStructuredBuffer<Met> Found;
        RWStructuredBuffer<uint> Blocked;

        RayDesc RayOf(Asked asked)
        {
            RayDesc ray;
            ray.Origin = asked.from;
            ray.Direction = asked.way;
            ray.TMin = 0;
            ray.TMax = asked.farthest;
            return ray;
        }

        [numthreads(1, 1, 1)]
        void Find_CS(uint3 id : SV_DispatchThreadID)
        {
            RayHit hit;
            bool isFound = FindNearest(RayOf(Rays[id.x]), hit);
            Met met;
            met.normal = hit.normal;
            met.distance = isFound ? hit.distance : -1;
            met.tangent = hit.tangent;
            met.uv = hit.uv;
            met.instance = hit.instance;
            met.triangle = hit.triangle;
            Found[id.x] = met;
        }

        [numthreads(1, 1, 1)]
        void Block_CS(uint3 id : SV_DispatchThreadID) { Blocked[id.x] = IsBlocked(RayOf(Rays[id.x])) ? 1 : 0; }

        float4 Whole_VS(uint id : SV_VertexID) : SV_Position
        {
            return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, 0.5, 1);
        }

        // Straight ahead from each pixel, a unit apart: blue where something is met.
        float4 Seen_PS(float4 at : SV_Position) : SV_Target
        {
            RayDesc ray;
            ray.Origin = float3(at.xy, 0);
            ray.Direction = float3(0, 0, 1);
            ray.TMin = 0;
            ray.TMax = 1000;
            return float4(0, 0, IsBlocked(ray) ? 1 : 0, 1);
        }

        technique Find { pass { ComputeShader = Find_CS; } }
        technique Block { pass { ComputeShader = Block_CS; } }
        technique Seen { pass { VertexShader = Whole_VS; PixelShader = Seen_PS; } }
        """;

    // A square two units wide facing the viewer, its texture upright on it: the first triangle is the upper left one.
    private static readonly MeshVertex[] Square =
    [
        MakeVertex(-1, -1), MakeVertex(1, -1), MakeVertex(-1, 1), MakeVertex(1, 1)
    ];

    private static readonly uint[] Corners = [0, 1, 2, 2, 1, 3];

    private readonly List<IDisposable> _made = [];
    private IMainGraphicsDevice _metal;
    private IGraphicsDevice _device;
    private Effect _effect;
    private IBuffer _vertices;
    private IBuffer _indices;
    private RayTracingGeometry _square;
    private RayTracingScene _scene;

    [SetUp]
    public void OpenCard()
    {
        _metal = Cards.OpenMetal();
        if (!_metal.IsRayTracingEnabled)
        {
            Assert.Ignore("This graphics card traces no rays.");
        }

        _device = _metal.CreateRenderDevice();
        var path = Path.Combine(AppContext.BaseDirectory, "Rays.fx");
        var compiled = EffectCompiler.Compile(Source, path, includeDirectoryList: [AppContext.BaseDirectory]);
        Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));
        _effect = new Effect(_device, compiled.EffectData);
        _vertices = Keep(MakeBuffer(Square));
        _indices = Keep(MakeBuffer(Corners));
        _square = Keep(RayTracingGeometry.New(_device, _vertices, _indices, "Square"));
        _scene = Keep(RayTracingScene.New(_device, "Scene"));
        _effect.Parameters["RayScene"].SetResource(_scene);
        _effect.Parameters["sampleType"].SetResource(SamplerStates.PixelatedClampToEdge);
    }

    [TearDown]
    public void CloseCard()
    {
        if (_device != null)
        {
            _device.DeviceWaitIdle();
            _made.ForEach(made => made.Dispose());
            _made.Clear();
            _effect?.Dispose();
        }

        var isLost = _metal?.IsLost ?? false;
        _metal?.Dispose();
        (_metal, _device, _effect) = (null, null, null);
        Assert.That(isLost, Is.False);
    }

    [Test]
    public void ARay_FindsTheNearestCopy_AndMissesPastItsSide()
    {
        RayTracingInstance[] copies = [Place(0, 0, 8), Place(0, 0, 5)];

        var met = Trace(copies, [Ahead(-0.5f, -0.25f), Ahead(0.5f, 0.75f), Ahead(1.01f, 0), Ahead(0, 0, 4.9f)]);

        Assert.Multiple(() =>
        {
            Assert.That(met[0].Distance, Is.EqualTo(5).Within(1e-5f));
            Assert.That(met[0].Instance, Is.EqualTo(1u), "its place in the list");
            Assert.That(met[0].Triangle, Is.Zero, "the upper left one");
            Assert.That(met[0].Texture.X, Is.EqualTo(0.25f).Within(1e-5f));
            Assert.That(met[0].Texture.Y, Is.EqualTo(0.375f).Within(1e-5f));
            Assert.That(met[1].Triangle, Is.EqualTo(1u), "the lower right one");
            Assert.That(met[1].Texture.X, Is.EqualTo(0.75f).Within(1e-5f));
            Assert.That(met[1].Texture.Y, Is.EqualTo(0.875f).Within(1e-5f));
            Assert.That(met[2].Distance, Is.EqualTo(-1), "past the side");
            Assert.That(met[3].Distance, Is.EqualTo(-1), "nearer than the square");
        });
    }

    // The work of one frame may trace the scene, build it again and trace it anew.
    [Test]
    public void AMovedCopy_IsMetWhereItIsNow_AndWasMetWhereItWas()
    {
        var before = Keep(MakeResults<MetTriangle>(1));
        var after = Keep(MakeResults<MetTriangle>(1));
        GiveRays([Ahead(0, 0)]);
        GiveCopies(1);

        Run(() =>
        {
            _scene.Build([Place(0, 0, 5)]);
            Find(before, 1);
            _scene.Build([Place(0, 0, 9)]);
            Find(after, 1);
        });

        Assert.That(before.GetData<MetTriangle>()[0].Distance, Is.EqualTo(5).Within(1e-5f));
        Assert.That(after.GetData<MetTriangle>()[0].Distance, Is.EqualTo(9).Within(1e-5f));
    }

    // Turned a quarter around Y the square looks along X; mirrored, its bitangent goes the other way.
    [Test]
    public void ATurnedAndMirroredCopy_TurnsItsNormalAndTangent()
    {
        var turned = Matrix4x4.CreateRotationY(MathF.PI / 2);
        var mirrored = Matrix4x4.CreateScale(-2f, 1f, 1f);
        RayTracingInstance[] copies =
        [
            new(_square, turned * Matrix4x4.CreateTranslation(5f, 0f, 0f)),
            new(_square, mirrored * Matrix4x4.CreateTranslation(0f, 0f, 5f))
        ];

        var met = Trace(copies, [Look(new Vector3F(0, 0, 0.5f), new Vector3F(1, 0, 0)), Ahead(1.5f, 0)]);

        var facing = Vector3F.TransformNormal(new Vector3F(0, 0, -1), turned);
        var along = Vector3F.TransformNormal(new Vector3F(1, 0, 0), turned);
        Assert.Multiple(() =>
        {
            Assert.That(met[0].Distance, Is.EqualTo(5).Within(1e-5f));
            AssertNear(met[0].Normal, facing);
            AssertNear(met[0].Tangent, along);
            Assert.That(met[0].BitangentSide, Is.EqualTo(1));
            Assert.That(met[1].Distance, Is.EqualTo(5).Within(1e-5f), "wider than it was");
            Assert.That(met[1].Texture.X, Is.EqualTo(0.125f).Within(1e-5f), "from the other side");
            AssertNear(met[1].Normal, new Vector3F(0, 0, -1));
            AssertNear(met[1].Tangent, new Vector3F(-2, 0, 0));
            Assert.That(met[1].BitangentSide, Is.EqualTo(-1));
        });
    }

    // Leaning half way between two axes and stretched along one, a surface turns its normal toward the other.
    [Test]
    public void AStretchedCopy_KeepsItsNormalAcrossItsSurface([Values(1, -1)] int side)
    {
        var stretched = Matrix4x4.CreateRotationY(MathF.PI / 4) * Matrix4x4.CreateScale(3f * side, 1f, 0.01f);
        var copy = new RayTracingInstance(_square, stretched * Matrix4x4.CreateTranslation(0f, 0f, 5f));

        var met = Trace([copy], [Ahead(0.3f, 0)])[0];

        var along = Vector3F.TransformNormal(new Vector3F(1, 0, 0), stretched);
        Assert.Multiple(() =>
        {
            Assert.That(met.Distance, Is.Not.EqualTo(-1));
            Assert.That(met.Normal.Length(), Is.EqualTo(1).Within(1e-5f));
            Assert.That(Vector3F.Dot(met.Normal, along), Is.Zero.Within(1e-5f));
            Assert.That(met.Normal.Z, Is.LessThan(-0.99f), "toward the one who looks");
        });
    }

    // A hundred kilometers away, the size of a hill, its edge is where it should be to the last bits of a float.
    [Test]
    public void AFarCopy_IsMetExactly()
    {
        const float distance = 100_000;
        const float size = 500;
        var hill = new RayTracingInstance(_square,
            Matrix4x4.CreateScale(size, size, 1f) * Matrix4x4.CreateTranslation(-distance, 0f, distance));

        var met = Trace([hill],
        [
            Look(Vector3F.Zero, new Vector3F(-distance + size - 1, 0, distance)),
            Look(Vector3F.Zero, new Vector3F(-distance + size + 1, 0, distance))
        ]);

        Assert.That(met[0].Distance, Is.EqualTo(1).Within(1e-6f), "in lengths of the direction");
        Assert.That(met[0].Texture.X, Is.EqualTo(1 - 0.5f / size).Within(1e-4f));
        Assert.That(met[1].Distance, Is.EqualTo(-1));
    }

    // The left half of the square's texture is clear: a masked copy lets rays through there, an opaque one does not.
    [Test]
    public void AClearTexel_LetsTheRayThrough_WhereTheCopyIsMasked()
    {
        var picture = Keep(_device.CreateTexture(new TextureDescription
        {
            Width = 2, Height = 1, Depth = 1, ArrayLayers = 1, MipLevels = 1, Samples = MSAALevel.None,
            Format = PixelFormat.R8G8B8A8_UNORM, DesiredImageLayout = TextureLayout.ShaderRead,
            ImageAspect = TextureAspects.Color, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination,
            Dimension = TextureDimension.Texture2D
        }, [255, 255, 255, 0, 255, 255, 255, 255]));
        var number = _device.DescriptorManager.TextureIndex(picture);
        RayTracingInstance[] copies =
        [
            Place(0, 0, 5) with { IsOpaque = false }, Place(0, 0, 8), Place(10, 0, 5) with { IsOpaque = false }
        ];
        MeshInstance[] looks = [Look(number, 0.5f), Look(MeshInstance.NoMap, 0), Look(number, 0.5f)];
        AskedRay[] rays = [Ahead(-0.5f, 0), Ahead(0.5f, 0), Ahead(9.5f, 0), Ahead(10.5f, 0)];

        var met = Trace(copies, rays, looks);
        var blocked = Keep(MakeResults<uint>(rays.Length));
        Run(() =>
        {
            _effect.Parameters["Blocked"].SetResource(blocked);
            _effect.Techniques["Block"].Passes[0].Apply();
            _device.Dispatch((uint)rays.Length);
        });

        Assert.Multiple(() =>
        {
            Assert.That(met[0].Instance, Is.EqualTo(1u), "through the clear half, to what is behind");
            Assert.That(met[0].Distance, Is.EqualTo(8).Within(1e-5f));
            Assert.That(met[1].Instance, Is.Zero);
            Assert.That(met[2].Distance, Is.EqualTo(-1), "through the clear half, to nothing");
            Assert.That(met[3].Instance, Is.EqualTo(2u));
            Assert.That(blocked.GetData<uint>(), Is.EqualTo(new uint[] { 1, 1, 0, 1 }));
        });
    }

    // Built within each frame, before the pixels that trace it, while the frames before are still drawn. The mesh is
    // let go of by the last frame, which traces it too.
    [Test]
    public void PixelsOfAFrame_TraceTheSceneBuiltInIt()
    {
        var passing = RayTracingGeometry.New(_device, _vertices, _indices);
        var targets = Enumerable.Range(0, 5).Select(_ =>
            Keep(RenderTarget.New(_device, Side, Side, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM))).ToArray();
        GiveCopies(1);

        for (var frame = 0; frame < targets.Length; frame++)
        {
            _device.SetRenderTargets(targets[frame]);
            _device.ClearColor = Colors.Black;
            Assert.That(_device.BeginDraw(), Is.True);
            _scene.Build([new RayTracingInstance(passing, Matrix4x4.CreateTranslation(ColumnOf(frame), 5f, 5f))]);
            if (frame == targets.Length - 1)
            {
                _device.AddToDeferDisposeQueue(passing);
            }

            _device.SetVertexTypes();
            _device.PrimitiveTopology = PrimitiveType.TriangleList;
            _device.ColorBlendEnabled = false;
            _device.CullMode = CullMode.None;
            _effect.Techniques["Seen"].Passes[0].Apply();
            _device.Draw(3, 1);
            _device.EndDraw();
            _device.Submit();
            _device.FrameEnded();
        }

        for (var frame = 0; frame < targets.Length; frame++)
        {
            var column = ColumnOf(frame);
            using var image = targets[frame].ToImage();
            var pixels = new byte[Side * Side * 4];
            Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
            var seen = Enumerable.Range(0, Side * Side).Where(at => pixels[at * 4 + 2] == 255).ToArray();
            Assert.That(seen, Is.EqualTo(new[]
            {
                4 * Side + column - 1, 4 * Side + column, 5 * Side + column - 1, 5 * Side + column
            }), $"frame {frame}");
        }
    }

    // Also not built at all, and none given.
    [Test]
    public void ASceneOfNothing_IsMissed()
    {
        AskedRay[] rays = [Ahead(0, 0)];
        var met = Keep(MakeResults<MetTriangle>(1));
        GiveRays(rays);
        GiveCopies(1);
        Run(() => Find(met, 1));
        Assert.That(met.GetData<MetTriangle>()[0].Distance, Is.EqualTo(-1), "not built");

        Assert.That(Trace([Place(0, 0, 5)], rays)[0].Distance, Is.EqualTo(5).Within(1e-5f));
        Assert.That(Trace([], rays)[0].Distance, Is.EqualTo(-1), "emptied");

        _effect.Parameters["RayScene"].SetResource((RayTracingScene)null);
        Run(() => Find(met, 1));
        Assert.That(met.GetData<MetTriangle>()[0].Distance, Is.EqualTo(-1), "none given");
    }

    // What the scene outgrows is let go of, though the work being recorded traced it before.
    [Test]
    public void ASceneOutgrownWhileRecording_IsStillTracedAsItWas()
    {
        var copies = Enumerable.Range(0, 10_000).Select(index => Place(index * 3, 0, 9)).ToArray();
        var before = Keep(MakeResults<MetTriangle>(1));
        var after = Keep(MakeResults<MetTriangle>(1));
        GiveRays([Ahead(0, 0)]);
        GiveCopies(copies.Length);
        Trace([Place(0, 0, 7)], [Ahead(0, 0)]);
        var small = _scene.DeviceMemoryBytes;

        Run(() =>
        {
            _scene.Build([Place(0, 0, 5)]);
            Find(before, 1);
            _scene.Build(copies);
            _metal.ReleaseRetired();
            Find(after, 1);
        });

        Assert.That(_scene.DeviceMemoryBytes, Is.GreaterThan(small), "it did outgrow what it had");
        Assert.That(before.GetData<MetTriangle>()[0].Distance, Is.EqualTo(5).Within(1e-5f));
        Assert.That(after.GetData<MetTriangle>()[0].Distance, Is.EqualTo(9).Within(1e-5f));
    }

    // Refused the memory to grow, the first or the second it asks for, a scene is what it was, and grows once there is
    // memory.
    [Test]
    public void ASceneRefusedMemory_IsTracedAsItWas([Values(0, 1)] int given)
    {
        AskedRay[] rays = [Ahead(0, 0)];
        var copies = Enumerable.Range(0, 1000).Select(index => Place(index * 3, 0, 9)).ToArray();
        var met = Keep(MakeResults<MetTriangle>(1));
        Assert.That(Trace([Place(0, 0, 5)], rays)[0].Distance, Is.EqualTo(5).Within(1e-5f));

        _metal.RefuseMemory(1, given);
        Assert.That(() => Run(() => _scene.Build(copies)), Throws.InstanceOf<OutOfDeviceMemoryException>());
        _metal.RefuseMemory(0);

        Run(() => Find(met, 1));
        Assert.That(met.GetData<MetTriangle>()[0].Distance, Is.EqualTo(5).Within(1e-5f));
        Assert.That(Trace(copies, rays)[0].Distance, Is.EqualTo(9).Within(1e-5f));
    }

    // As a mesh its joints bend: within one frame it is traced, moved far from where it was made and traced anew.
    [Test]
    public void AMovedMesh_IsMetWhereItIsNow_AndWasMetWhereItWas()
    {
        var movable = Keep(RayTracingGeometry.NewMovable(_device, _vertices, _indices));
        var aside = Keep(MakeBuffer(Array.ConvertAll(Square, vertex => vertex with
        {
            Position = vertex.Position * 3f + new Vector3F(100, 0, 2)
        })));
        RayTracingInstance[] copies = [new(movable, Matrix4x4.CreateTranslation(0f, 0f, 5f))];
        var before = Keep(MakeResults<MetTriangle>(2));
        var after = Keep(MakeResults<MetTriangle>(2));
        GiveRays([Ahead(0.5f, 0.5f), Ahead(102.5f, 2.5f)]);
        GiveCopies(1);

        Run(() =>
        {
            _scene.Build(copies);
            Find(before, 2);
            movable.Move(aside, _indices);
            _scene.Build(copies);
            Find(after, 2);
        });

        Assert.That(before.GetData<MetTriangle>().Select(met => met.Distance), Is.EqualTo(new[] { 5f, -1f }));
        Assert.That(after.GetData<MetTriangle>().Select(met => met.Distance), Is.EqualTo(new[] { -1f, 7f }));
        Assert.That(after.GetData<MetTriangle>()[1].Triangle, Is.EqualTo(1u));
    }

    [Test]
    public void AMeshIsNotMoved_WhereItMayNot()
    {
        var movable = Keep(RayTracingGeometry.NewMovable(_device, _vertices, _indices));
        var one = Keep(MakeBuffer(new uint[] { 0, 1, 2 }));
        var fewer = Keep(MakeBuffer(Square[..3]));

        Assert.Multiple(() =>
        {
            Assert.That(() => Run(() => _square.Move(_vertices, _indices)), Throws.InvalidOperationException);
            Assert.That(() => Run(() => movable.Move(_vertices, one)), Throws.ArgumentException, "other triangles");
            Assert.That(() => Run(() => movable.Move(fewer, _indices)), Throws.ArgumentException, "fewer vertices");
            Assert.That(() => movable.Move(_vertices, _indices), Throws.InvalidOperationException, "outside a frame");
        });
    }

    [Test]
    public void AMovableMeshRefusedMemory_SaysSo_AndIsMadeOnceThereIsSome([Values(0, 1)] int given)
    {
        // Memory to move them by would be the third asked for: the M6 needs none, of 20,000 triangles either.
        _metal.RefuseMemory(1, given);
        Assert.That(() => RayTracingGeometry.NewMovable(_device, _vertices, _indices),
            Throws.InstanceOf<OutOfDeviceMemoryException>());
        _metal.RefuseMemory(0);

        var made = Keep(RayTracingGeometry.NewMovable(_device, _vertices, _indices));
        Assert.That(made.DeviceMemoryBytes, Is.GreaterThan(0));
    }

    [Test]
    public void AMeshRefusedMemory_SaysSo_AndIsMadeOnceThereIsSome([Values(0, 1)] int given)
    {
        _metal.RefuseMemory(1, given);
        Assert.That(() => RayTracingGeometry.New(_device, _vertices, _indices),
            Throws.InstanceOf<OutOfDeviceMemoryException>());
        _metal.RefuseMemory(0);

        var made = Keep(RayTracingGeometry.New(_device, _vertices, _indices));
        Assert.That(made.DeviceMemoryBytes, Is.GreaterThan(0));
    }

    // As models are loaded: beside one another, off the thread that draws. That no thread changes the list of memory as
    // another commits work shows only under MTL_SHADER_VALIDATION=1.
    [Test]
    public void MeshesMadeOnOtherThreads_AreMet()
    {
        var made = new RayTracingGeometry[64];
        Parallel.For(0, made.Length, index => made[index] = RayTracingGeometry.New(_device, _vertices, _indices));
        Array.ForEach(made, geometry => Keep(geometry));

        var met = Trace([
            .. made.Select((geometry, index) => new RayTracingInstance(geometry,
                Matrix4x4.CreateTranslation(index * 3f, 0f, 5f + index)))
        ], [.. made.Select((_, index) => Ahead(index * 3, 0))]);

        Assert.That(met.Select(triangle => triangle.Distance),
            Is.EqualTo(Enumerable.Range(5, made.Length).Select(distance => (float)distance)).Within(1e-4f));
    }

    [Test]
    public void AGrowingScene_HoldsEveryCopy()
    {
        for (var count = 1; count <= 10_000; count *= 10)
        {
            var copies = Enumerable.Range(0, count).Select(index => Place(index * 3, 0, 5 + index % 7)).ToArray();
            var rays = Enumerable.Range(0, count).Select(index => Ahead(index * 3 + 0.5f, 0)).ToArray();

            var met = Trace(copies, rays);

            for (var index = 0; index < count; index++)
            {
                Assert.That(met[index].Instance, Is.EqualTo((uint)index));
                Assert.That(met[index].Distance, Is.EqualTo(5 + index % 7).Within(1e-3f));
            }
        }

        Assert.That(_scene.DeviceMemoryBytes, Is.GreaterThan(0));
    }

    [Test]
    public void VerticesWithoutIndices_MakeTrianglesInTheirOrder()
    {
        var corners = Keep(MakeBuffer(Corners.Select(corner => Square[corner].Position).ToArray()));
        var plain = Keep(RayTracingGeometry.New(_device, corners));

        var met = Trace([new RayTracingInstance(plain, Matrix4x4.CreateTranslation(0f, 0f, 3f))], [Ahead(0.5f, 0.5f)]);

        Assert.That(met[0].Distance, Is.EqualTo(3).Within(1e-5f));
        Assert.That(met[0].Triangle, Is.EqualTo(1u));
    }

    [Test]
    public void WhatMakesNoTriangles_IsRefused()
    {
        var flat = Keep(MakeBuffer(new Vector2F[4]));
        var two = Keep(MakeBuffer(new uint[2]));
        var narrow = Keep(MakeBuffer(new ushort[3]));
        var gone = RayTracingGeometry.New(_device, _vertices, _indices);
        gone.Dispose();

        Assert.Multiple(() =>
        {
            Assert.That(() => RayTracingGeometry.New(_device, flat, _indices), Throws.ArgumentException);
            Assert.That(() => RayTracingGeometry.New(_device, _vertices), Throws.ArgumentException, "four corners");
            Assert.That(() => RayTracingGeometry.New(_device, _vertices, two), Throws.ArgumentException);
            Assert.That(() => RayTracingGeometry.New(_device, _vertices, narrow), Throws.ArgumentException);
            Assert.That(() => _scene.Build([Place(0, 0, 5)]), Throws.InvalidOperationException, "outside a frame");
            Assert.That(() => Run(() => _scene.Build([new RayTracingInstance(gone, Matrix4x4F.Identity)])),
                Throws.InstanceOf<ObjectDisposedException>());
        });
    }

    [Test]
    public void ACardThatTracesNoRays_SaysSo()
    {
        using var vulkan = Cards.OpenVulkan();
        using var device = vulkan.CreateRenderDevice();

        Assert.That(vulkan.IsRayTracingEnabled, Is.False);
        Assert.That(() => RayTracingScene.New(device), Throws.InstanceOf<NotSupportedException>());
    }

    private static MeshVertex MakeVertex(float x, float y)
    {
        var texture = new Vector2F((x + 1) / 2, (y + 1) / 2);
        return new MeshVertex(new Vector3F(x, y, 0), new Vector3F(0, 0, -1), Colors.White, texture, texture, texture,
            texture, new Vector4F(1, 0, 0, 1), new Vector3F(0, 1, 0));
    }

    private static AskedRay Ahead(float x, float y, float farthest = Far) =>
        new(new Vector3F(x, y, 0), farthest, new Vector3F(0, 0, 1));

    private static int ColumnOf(int frame) => 2 + frame * 3;

    private static AskedRay Look(Vector3F from, Vector3F way) => new(from, Far, way);

    private static MeshInstance Look(uint texture, float cutoff) => new(Matrix4x4F.Identity, Vector4F.One, 0, 0,
        texture, cutoff, Vector4F.Zero, Vector4F.Zero, default);

    private static void AssertNear(Vector3F actual, Vector3F expected) =>
        Assert.That((actual - expected).Length(), Is.LessThan(1e-5f), $"{actual}, not {expected}");

    private RayTracingInstance Place(float x, float y, float z) =>
        new(_square, Matrix4x4.CreateTranslation(x, y, z));

    private MetTriangle[] Trace(RayTracingInstance[] copies, AskedRay[] rays) =>
        Trace(copies, rays, Array.ConvertAll(copies, _ => Look(MeshInstance.NoMap, 0)));

    private MetTriangle[] Trace(RayTracingInstance[] copies, AskedRay[] rays, MeshInstance[] looks)
    {
        var found = Keep(MakeResults<MetTriangle>(rays.Length));
        GiveRays(rays);
        GiveCopies([
            .. looks.Zip(copies, (look, copy) => new MeshInstance(copy.World, look.Albedo, 0, 0, look.Texture,
                look.AlphaCutoff, look.Emission, look.Surface, look.Maps))
        ]);
        Run(() =>
        {
            _scene.Build(copies);
            Find(found, rays.Length);
        });
        return found.GetData<MetTriangle>();
    }

    private void Find(IBuffer found, int count)
    {
        _effect.Parameters["Found"].SetResource(found);
        _effect.Techniques["Find"].Passes[0].Apply();
        _device.Dispatch((uint)count);
    }

    private void GiveRays(AskedRay[] rays) => _effect.Parameters["Rays"].SetResource(Keep(MakeBuffer(rays)));

    private void GiveCopies(int count) =>
        GiveCopies(Enumerable.Repeat(Look(MeshInstance.NoMap, 0), count).ToArray());

    // Every copy is of the square.
    private void GiveCopies(MeshInstance[] copies)
    {
        if (copies.Length == 0)
        {
            return;
        }

        var mesh = new RayMesh(_vertices.GetDeviceAddress(), _indices.GetDeviceAddress(), 0, 0, 0, 0);
        var meshes = Keep(MakeBuffer(Enumerable.Repeat(mesh, copies.Length).ToArray()));
        _effect.Parameters["RayCopies"].SetValue(Keep(MakeBuffer(copies)).GetDeviceAddress());
        _effect.Parameters["RayMeshes"].SetValue(meshes.GetDeviceAddress());
    }

    private IBuffer MakeBuffer<T>(T[] data) where T : unmanaged => Buffer.New(_device, data,
        BufferUsageFlags.StorageBuffer | BufferUsageFlags.ShaderDeviceAddress);

    private IBuffer MakeResults<T>(int count) where T : unmanaged => Buffer.New(_device,
        (ulong)(count * Marshal.SizeOf<T>()), BufferUsageFlags.StorageBuffer, BufferMemoryUsage.ReadFromGpu);

    private T Keep<T>(T made) where T : IDisposable
    {
        _made.Add(made);
        return made;
    }

    private void Run(Action record)
    {
        _device.SubmitCompute(record);
        _device.DeviceWaitIdle();
    }
}
