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
using Vector3F = Adamantium.Mathematics.Vector3<float>;
using Vector4F = Adamantium.Mathematics.Vector4<float>;

namespace Adamantium.Engine.MetalTests;

/// <summary>The normals the lit effects give a pixel, whatever the copy or the joint does to the mesh.</summary>
[TestFixture]
public class NormalsTests
{
    private const int Side = 4;

    private const string Source = """
        #include "Includes/MeshPixel.fxh"

        float4 Normal_PS(LIT_PIXEL input) : SV_Target { return float4(input.viewNormal, 1); }

        technique Placed { pass { VertexShader = Lit_VS; PixelShader = Normal_PS; } }
        technique Bent { pass { VertexShader = LitSkinned_VS; PixelShader = Normal_PS; } }
        """;

    // One way more than another, mirrored, tiny, as large as stars, and turned as well.
    private static readonly Matrix4x4F[] Stretches =
    [
        Matrix4x4F.Identity, Matrix4x4.CreateScale(3f, 1f, 1f), Matrix4x4.CreateScale(-3f, 1f, 1f),
        Matrix4x4.CreateScale(0.001f, 0.001f, 0.004f), Matrix4x4.CreateScale(1e12f, 1e12f, 2e12f),
        Matrix4x4.CreateScale(2f, 1f, 1f) * Matrix4x4.CreateRotationY(1f)
    ];

    // The whole picture, of a surface said to lean half way between X and Z.
    private static readonly Vector3F[] Corners = [new(-1, -1, 0.5f), new(3, -1, 0.5f), new(-1, 3, 0.5f)];

    private IMainGraphicsDevice _metal;
    private IGraphicsDevice _device;
    private Effect _effect;

    [SetUp]
    public void OpenCard()
    {
        _metal = Cards.OpenMetal();
        _device = _metal.CreateRenderDevice();
        var path = Path.Combine(AppContext.BaseDirectory, "Normals.fx");
        var compiled = EffectCompiler.Compile(Source, path, includeDirectoryList: [AppContext.BaseDirectory]);
        Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));
        _effect = new Effect(_device, compiled.EffectData);
        _effect.Parameters["view"].SetValue(Matrix4x4F.Identity);
    }

    [TearDown]
    public void CloseCard()
    {
        _effect?.Dispose();
        _metal?.Dispose();
    }

    [Test]
    public void ACopyStretchedOneWay_KeepsItsNormalAcrossItsSurface([Range(0, 5)] int stretch)
    {
        var vertices = Corners.Select(corner => new MeshVertex { Position = corner, Normal = Leaning(-1) }).ToArray();
        CheckAcross(Draw("Placed", vertices, Stretches[stretch], Matrix4x4F.Identity), Stretches[stretch]);
    }

    [Test]
    public void AJointStretchedOneWay_KeepsTheNormalAcrossTheSurface([Range(0, 5)] int stretch)
    {
        var vertices = Corners.Select(corner => new SkinnedMeshVertex
        {
            Position = corner, Normal = Leaning(-1), JointWeights = Vector4F.UnitX
        }).ToArray();
        CheckAcross(Draw("Bent", vertices, Matrix4x4F.Identity, Stretches[stretch]), Stretches[stretch]);
    }

    private static Vector3F Leaning(float z) => Vector3F.Normalize(new Vector3F(1, 0, z));

    // Outward is where the mesh had it: the way its normal went, carried along, is on that side.
    private static void CheckAcross(Vector3F normal, Matrix4x4F stretch)
    {
        var along = Vector3F.Normalize(Vector3F.TransformNormal(Leaning(1), stretch));
        var outward = Vector3F.Normalize(Vector3F.TransformNormal(Leaning(-1), stretch));
        Assert.Multiple(() =>
        {
            Assert.That(normal.Length(), Is.EqualTo(1).Within(1e-5f));
            Assert.That(Vector3F.Dot(normal, along), Is.Zero.Within(1e-5f), "across the surface");
            Assert.That(Vector3F.Dot(normal, outward), Is.GreaterThan(0), "outward");
        });
    }

    /// <summary>The normal in the middle of the picture, the surface filling it however it is stretched.</summary>
    private Vector3F Draw<TVertex>(string technique, TVertex[] vertices, Matrix4x4F world, Matrix4x4F joint)
        where TVertex : unmanaged
    {
        const BufferUsageFlags readByAddress = BufferUsageFlags.StorageBuffer | BufferUsageFlags.ShaderDeviceAddress;
        MeshInstance[] copies =
        [
            new(world, Vector4F.One, 0, 1, MeshInstance.NoMap, 0, Vector4F.Zero, Vector4F.Zero, default)
        ];
        using var instances = Buffer.New(_device, copies, readByAddress);
        using var palette = Buffer.New(_device, new[] { joint }, readByAddress);
        using var corners = Buffer.New(_device, vertices, BufferUsageFlags.VertexBuffer);
        using var target = RenderTarget.New(_device, Side, Side, MSAALevel.None, PixelFormat.R32G32B32A32_SFLOAT);
        _effect.Parameters["viewProjection"].SetValue(Matrix4x4F.Invert(joint * world));
        _effect.Parameters["Instances"].SetValue(instances.GetDeviceAddress());
        _effect.Parameters["Palettes"].SetValue(palette.GetDeviceAddress());

        _device.SetRenderTargets(target);
        _device.ClearColor = Colors.Black;
        Assert.That(_device.BeginDraw(), Is.True);
        _device.SetVertexTypes(typeof(TVertex));
        _device.SetVertexBuffer(corners);
        _device.PrimitiveTopology = PrimitiveType.TriangleList;
        _device.ColorBlendEnabled = false;
        _device.CullMode = CullMode.None;
        _effect.Techniques[technique].Passes[0].Apply();
        _device.Draw((uint)vertices.Length, 1);
        _device.EndDraw();
        _device.Submit();
        _device.FrameEnded();

        using var image = target.ToImage();
        var floats = new float[Side * Side * 4];
        Marshal.Copy(image.DataPointer, floats, 0, floats.Length);
        return new Vector3F(floats.AsSpan((Side * Side / 2 + Side / 2) * 4, 3));
    }
}
