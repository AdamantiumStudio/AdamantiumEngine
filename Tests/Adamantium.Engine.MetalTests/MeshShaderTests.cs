using System.Runtime.InteropServices;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Imaging;
using Adamantium.Mathematics;
using NUnit.Framework;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.MetalTests;

/// <summary>Mesh passes draw what vertices would; Vulkan on a Mac has none to compare with.</summary>
[TestFixture]
public class MeshShaderTests
{
    private const int Side = 16;

    // Each triangle is in a corner of its own and no two sides of it are alike, so a turned picture is another one.
    private const string Source = """
        struct MeshVertex { float4 position : SV_Position; float2 at : TEXCOORD; };
        struct MeshPrimitive { nointerpolation float4 color : COLOR; };
        struct Payload { uint firsts[2]; float4 tint; };

        Texture2D Picture;
        [[vk::binding(0, 1)]] Texture2D Numbered[];
        uint Number;
        float4 Tint;
        StructuredBuffer<float4> Levels;
        RWStructuredBuffer<float4> Written;
        uint Last;

        groupshared Payload payload;

        // White, after work enough for what does not wait to read before it.
        float4 Slowly(float from)
        {
            float turned = from;
            for (int i = 0; i < 400; i++) turned = sin(turned) + from;
            return turned > 1e9 ? 0 : 1;
        }

        float4 Corner(uint id, float depth) { return float4(id == 1 ? 0.5 : -1, id == 2 ? 0.2 : -1, depth, 1); }

        float4 Whole(uint id) { return float4(id == 1 ? 3 : -1, id == 2 ? 3 : -1, 0.5, 1); }

        [shader("amplification")]
        [numthreads(2, 1, 1)]
        void TS(uint thread : SV_GroupThreadID, uint3 group : SV_GroupID)
        {
            payload.firsts[thread] = group.x * 2 + thread;
            payload.tint = Tint;
            GroupMemoryBarrierWithGroupSync();
            DispatchMesh(2, 1, 1, payload);
        }

        // One column of four for each group; the tint comes from the task shader's constants.
        [shader("mesh")]
        [outputtopology("triangle")]
        [numthreads(2, 1, 1)]
        void ColumnMS(uint thread : SV_GroupThreadID, uint3 group : SV_GroupID, in payload Payload given,
            out vertices MeshVertex vertices[4], out indices uint3 triangles[2],
            out primitives MeshPrimitive primitives[2])
        {
            SetMeshOutputCounts(4, 2);
            float left = given.firsts[group.x] * 0.5 - 1;
            for (uint i = 0; i < 2; i++)
            {
                vertices[thread * 2 + i].position = float4(left + i * 0.5, thread == 0 ? -1 : 1, 0.5, 1);
                vertices[thread * 2 + i].at = 0;
            }

            triangles[thread] = thread == 0 ? uint3(0, 1, 2) : uint3(2, 1, 3);
            primitives[thread].color = thread == 0 ? given.tint : 1 - given.tint;
        }

        [shader("mesh")]
        [outputtopology("triangle")]
        [numthreads(1, 1, 1)]
        void CornerMS(out vertices MeshVertex vertices[3], out indices uint3 triangles[1])
        {
            SetMeshOutputCounts(3, 1);
            for (uint i = 0; i < 3; i++)
            {
                vertices[i].position = Corner(i, 0.5);
                vertices[i].at = float2(i == 1, i == 2);
            }

            triangles[0] = uint3(0, 1, 2);
        }

        MeshVertex CornerVS(uint id : SV_VertexID)
        {
            MeshVertex made;
            made.position = Corner(id, 0.5);
            made.at = float2(id == 1, id == 2);
            return made;
        }

        [shader("mesh")]
        [outputtopology("line")]
        [numthreads(1, 1, 1)]
        void LineMS(out vertices MeshVertex vertices[2], out indices uint2 lines[1])
        {
            SetMeshOutputCounts(2, 1);
            for (uint i = 0; i < 2; i++)
            {
                vertices[i].position = float4(i == 0 ? -1 : 1, -0.9375, 0.5, 1);
                vertices[i].at = 0;
            }

            lines[0] = uint2(0, 1);
        }

        // Its color is what the mesh shader itself reads: a texture, one of the table and a constant.
        [shader("mesh")]
        [outputtopology("triangle")]
        [numthreads(1, 1, 1)]
        void ReadingMS(out vertices MeshVertex vertices[3], out indices uint3 triangles[1],
            out primitives MeshPrimitive primitives[1])
        {
            SetMeshOutputCounts(3, 1);
            for (uint i = 0; i < 3; i++)
            {
                vertices[i].position = Whole(i);
                vertices[i].at = 0;
            }

            uint width, height;
            Picture.GetDimensions(width, height);
            triangles[0] = uint3(0, 1, 2);
            primitives[0].color = Picture.Load(int3(width - 1, height - 1, 0)) + Numbered[Number].Load(int3(0, 0, 0)) +
                Tint;
        }

        [shader("mesh")]
        [outputtopology("triangle")]
        [numthreads(1, 1, 1)]
        void BufferMS(out vertices MeshVertex vertices[3], out indices uint3 triangles[1],
            out primitives MeshPrimitive primitives[1])
        {
            SetMeshOutputCounts(3, 1);
            for (uint i = 0; i < 3; i++)
            {
                vertices[i].position = Whole(i);
                vertices[i].at = 0;
            }

            triangles[0] = uint3(0, 1, 2);
            primitives[0].color = Levels[Last];
        }

        // Draws nothing seen; what it leaves is in the buffer.
        [shader("mesh")]
        [outputtopology("triangle")]
        [numthreads(64, 1, 1)]
        void WritingMS(uint thread : SV_GroupThreadID, uint3 group : SV_GroupID, out vertices MeshVertex vertices[3],
            out indices uint3 triangles[1])
        {
            SetMeshOutputCounts(0, 0);
            Written[group.x * 64 + thread] = Slowly(thread);
        }

        [numthreads(64, 1, 1)]
        void WritingCS(uint3 id : SV_DispatchThreadID) { Written[id.x] = Slowly(id.x); }

        float4 WholeVS(uint id : SV_VertexID) : SV_Position { return Whole(id); }

        float4 SlowPS(float4 at : SV_Position) : SV_Target { return Slowly(at.x + at.y); }

        MeshVertex BehindVS(uint id : SV_VertexID)
        {
            MeshVertex made;
            made.position = Whole(id);
            made.position.z = 0.7;
            made.at = 0;
            return made;
        }

        float4 AtPS(float4 position : SV_Position, float2 at : TEXCOORD) : SV_Target { return float4(at, 1, 1); }

        float4 ColorPS(float4 position : SV_Position, float2 at : TEXCOORD, nointerpolation float4 color : COLOR)
            : SV_Target
        {
            return color;
        }

        technique Columns { pass { TaskShader = TS; MeshShader = ColumnMS; PixelShader = ColorPS; } }
        technique Meshed { pass { MeshShader = CornerMS; PixelShader = AtPS; } }
        technique Vertices { pass { VertexShader = CornerVS; PixelShader = AtPS; } }
        technique Lines { pass { MeshShader = LineMS; PixelShader = AtPS; } }
        technique Reading { pass { MeshShader = ReadingMS; PixelShader = ColorPS; } }
        technique FromBuffer { pass { MeshShader = BufferMS; PixelShader = ColorPS; } }
        technique Writing { pass { MeshShader = WritingMS; } }
        technique Computing { pass { ComputeShader = WritingCS; } }
        technique Slow { pass { VertexShader = WholeVS; PixelShader = SlowPS; } }
        technique Behind { pass { VertexShader = BehindVS; PixelShader = AtPS; } }
        technique DepthAlone { pass { MeshShader = CornerMS; } }
        technique TaskedDepthAlone { pass { TaskShader = TS; MeshShader = ColumnMS; } }
        """;

    private const string Tessellated = """
        struct Point { float4 position : POSITION; };
        struct Constants { float edges[3] : SV_TessFactor; float inside : SV_InsideTessFactor; };
        Point VS(float2 position : POSITION) { Point made; made.position = float4(position, 0, 1); return made; }
        Constants Count(InputPatch<Point, 3> patch)
        {
            Constants constants;
            constants.edges[0] = constants.edges[1] = constants.edges[2] = constants.inside = 4;
            return constants;
        }

        [domain("tri")]
        [partitioning("integer")]
        [outputtopology("triangle_cw")]
        [outputcontrolpoints(3)]
        [patchconstantfunc("Count")]
        Point HS(InputPatch<Point, 3> patch, uint id : SV_OutputControlPointID) { return patch[id]; }

        [domain("tri")]
        float4 DS(Constants constants, float3 at : SV_DomainLocation, const OutputPatch<Point, 3> patch) : SV_Position
        {
            return patch[0].position * at.x + patch[1].position * at.y + patch[2].position * at.z;
        }

        float4 PS() : SV_Target { return 1; }
        technique T { pass { VertexShader = VS; HullShader = HS; DomainShader = DS; PixelShader = PS; } }
        """;

    private IMainGraphicsDevice _metal;
    private IGraphicsDevice _device;
    private RenderTarget _target;
    private Effect _effect;

    [SetUp]
    public void OpenCard()
    {
        _metal = Cards.OpenMetal();
        _device = _metal.CreateRenderDevice();
        _target = RenderTarget.New(_device, Side, Side, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);
        _effect = Compile(Source);
    }

    [TearDown]
    public void CloseCard() => _metal?.Dispose();

    [Test]
    public void TheCard_SaysItRunsMeshAndTaskShaders()
    {
        Assert.Multiple(() =>
        {
            Assert.That(_metal.IsMeshShaderEnabled, Is.True);
            Assert.That(_metal.IsTaskShaderEnabled, Is.True);
            Assert.That(_metal.IsTessellationEnabled, Is.False);
        });
    }

    // Upright, and with the same side facing the viewer.
    [TestCase(CullMode.None, true)]
    [TestCase(CullMode.Back, true)]
    [TestCase(CullMode.Front, false)]
    public void AMeshPass_DrawsAsVerticesDo(CullMode culled, bool isSeen)
    {
        var made = Draw("Meshed", () =>
        {
            SetCulling(culled);
            _device.DrawMeshTasks(1);
        });
        var drawn = Draw("Vertices", () =>
        {
            SetCulling(culled);
            _device.Draw(3, 1);
        });

        Assert.Multiple(() =>
        {
            Assert.That(made, Is.EqualTo(drawn));
            Assert.That(ReadBlue(made, 0, 0), Is.EqualTo(isSeen ? 255 : 0), "the upper left");
            Assert.That(ReadBlue(made, 0, Side - 1), Is.Zero, "the lower left");
        });
    }

    [Test]
    public void ATaskShader_HandsItsPayloadToTheMeshShadersItLaunches()
    {
        _effect.Parameters["Tint"].SetValue(new Vector4<float>(1, 0, 0, 1));

        // Two groups of tasks, each launching two columns.
        var pixels = Draw("Columns", () => _device.DrawMeshTasks(2));

        Assert.Multiple(() =>
        {
            for (var column = 0; column < 4; column++)
            {
                Assert.That(ReadColor(pixels, column * 4, 0), Is.EqualTo(Colors.Red), $"column {column}, upper left");
                Assert.That(ReadColor(pixels, column * 4 + 3, Side - 1), Is.EqualTo(new Color(0, 255, 255, 0)),
                    $"column {column}, lower right");
            }
        });
    }

    [Test]
    public void AMeshShader_ReadsTexturesTheTableAndConstants()
    {
        using var picture = Texture.CreateFrom(_device, TextureTests.Describe(1, 1), [255, 0, 0, 0]);
        using var numbered = Texture.CreateFrom(_device, TextureTests.Describe(1, 1), [0, 255, 0, 0]);
        _effect.Parameters["Picture"].SetResource(picture);
        _effect.Parameters["Number"].SetValue(_device.DescriptorManager.TextureIndex(numbered));
        _effect.Parameters["Tint"].SetValue(new Vector4<float>(0, 0, 0, 1));

        var pixels = Draw("Reading", () => _device.DrawMeshTasks(1));

        Assert.That(ReadColor(pixels, Side / 2, Side / 2), Is.EqualTo(new Color(255, 255, 0, 255)));
    }

    // As on Vulkan, mesh shaders take no topology, whichever a draw before left set.
    [TestCase(PrimitiveType.PatchList)]
    [TestCase(PrimitiveType.LineList)]
    public void AMeshPass_DrawsWhateverTopologyIsLeftSet(PrimitiveType topology)
    {
        var pixels = Draw("Meshed", () =>
        {
            _device.PrimitiveTopology = topology;
            _device.DrawMeshTasks(1);
        });

        Assert.That(ReadBlue(pixels, 0, 0), Is.EqualTo(255));
    }

    // Vulkan biases the depth of triangles alone; what a mesh shader makes is known from the shader.
    [TestCase("Meshed", false)]
    [TestCase("Lines", true)]
    public void DepthBias_MovesTheTrianglesOfAMeshShader_NotItsLines(string technique, bool isSeen)
    {
        using var depth = DepthStencilBuffer.New(_device, Side, Side, DepthFormat.Depth32, MSAALevel.None,
            TextureAspects.Depth);
        _device.SetDepthBuffer(depth);

        var pixels = Draw(technique, () =>
        {
            _device.ClearDepthInRect(new Rectangle<int>(0, 0, Side, Side), 0.5f);
            _device.DepthTestEnabled = true;
            _device.DepthCompareFunction = CompareFunction.LessOrEqual;
            _device.DepthBiasEnabled = true;
            _device.DepthBiasConstantFactor = 1000;
            _device.DrawMeshTasks(1);
        });

        Assert.That(ReadBlue(pixels, 1, 0), Is.EqualTo(isSeen ? 255 : 0));
    }

    // Metal ends the process over a mesh pipeline with no pixel shader.
    [TestCase("DepthAlone")]
    [TestCase("TaskedDepthAlone")]
    public void AMeshPass_WithoutAPixelShader_WritesTheDepthAlone(string technique)
    {
        using var depth = DepthStencilBuffer.New(_device, Side, Side, DepthFormat.Depth32, MSAALevel.None,
            TextureAspects.Depth);
        _device.SetDepthBuffer(depth);

        var pixels = Draw(technique, () =>
        {
            _device.ClearDepthInRect(new Rectangle<int>(0, 0, Side, Side), 1);
            _device.DepthTestEnabled = true;
            _device.DepthWriteEnable = true;
            _device.DepthCompareFunction = CompareFunction.Less;
            _device.DrawMeshTasks(1);
            _effect.Techniques["Behind"].Passes[0].Apply();
            _device.Draw(3, 1);
        });

        Assert.Multiple(() =>
        {
            Assert.That(ReadColor(pixels, 0, 0), Is.EqualTo(Colors.Black), "behind the depth written");
            Assert.That(ReadColor(pixels, Side - 1, Side - 1), Is.EqualTo(Colors.Blue), "beside it");
        });
    }

    [Test]
    public void AMeshPass_BlendsAndSmoothsItsEdges_AsVerticesDo()
    {
        using var smooth = RenderTarget.New(_device, Side, Side, MSAALevel.X4, PixelFormat.R8G8B8A8_UNORM);
        _device.MSAALevel = MSAALevel.X4;
        var once = Draw(smooth, "Meshed", () => _device.DrawMeshTasks(1));

        var made = Draw(smooth, "Meshed", () =>
        {
            Blend();
            _device.DrawMeshTasks(1);
            _device.DrawMeshTasks(1);
        });
        var drawn = Draw(smooth, "Vertices", () =>
        {
            Blend();
            _device.Draw(3, 1);
            _device.Draw(3, 1);
        });

        Assert.Multiple(() =>
        {
            Assert.That(made, Is.EqualTo(drawn));
            Assert.That(ReadColor(once, 4, 0).R, Is.InRange(1, 127));
            Assert.That(ReadColor(made, 4, 0).R, Is.EqualTo(2 * ReadColor(once, 4, 0).R).Within(1), "added up");
            Assert.That(made.Where((_, i) => i % 4 == 2).Distinct().Count(), Is.GreaterThan(2), "shades of the edge");
        });
    }

    [Test]
    public void VerticesAndMeshes_DrawnInTurn_KeepTheirOwnState()
    {
        using var picture = Texture.CreateFrom(_device, TextureTests.Describe(1, 1), [0, 0, 0, 0]);
        _effect.Parameters["Picture"].SetResource(picture);
        _effect.Parameters["Number"].SetValue(_device.DescriptorManager.TextureIndex(picture));
        _effect.Parameters["Tint"].SetValue(new Vector4<float>(1, 0, 0, 1));
        var corner = Draw("Vertices", () => _device.Draw(3, 1));

        var pixels = Draw("Vertices", () =>
        {
            _device.Draw(3, 1);
            _effect.Techniques["Reading"].Passes[0].Apply();
            _device.DrawMeshTasks(1);
            _effect.Techniques["Vertices"].Passes[0].Apply();
            _device.Draw(3, 1);
        });

        Assert.Multiple(() =>
        {
            Assert.That(ReadColor(pixels, 0, 0), Is.EqualTo(ReadColor(corner, 0, 0)), "vertices, over the mesh");
            Assert.That(ReadColor(pixels, Side - 1, Side - 1), Is.EqualTo(Colors.Red), "the mesh, over the first");
        });
    }

    // These show that the read works, not that each wait is needed: a card may keep the order without it.
    [Test]
    public void AMeshShader_ReadsTheTexture_DrawnJustBefore()
    {
        const int large = 2048;
        using var before = RenderTarget.New(_device, large, large, MSAALevel.None, PixelFormat.R8G8B8A8_UNORM);
        using var clear = Texture.CreateFrom(_device, TextureTests.Describe(1, 1), [0, 0, 0, 0]);
        _effect.Parameters["Picture"].SetResource(before);
        _effect.Parameters["Number"].SetValue(_device.DescriptorManager.TextureIndex(clear));
        _effect.Parameters["Tint"].SetValue(new Vector4<float>(0, 0, 0, 0));

        var pixels = Draw("Slow", () =>
        {
            _device.BeginRendering(new RenderingDescription
            {
                Colors = new IRenderTarget[] { before }, ColorLoad = LoadAction.Clear, ClearColor = Colors.Red
            });
            _device.SetViewports(new Viewport<float>(0, 0, large, large, 0, 1));
            _device.SetScissors(new Rectangle<int>(0, 0, large, large));
            _device.Draw(3, 1);
            _device.EndRendering();
            _effect.Techniques["Reading"].Passes[0].Apply();
            _device.DrawMeshTasks(1);
        });

        Assert.That(ReadColor(pixels, Side / 2, Side / 2), Is.EqualTo(Colors.White));
    }

    [TestCase("Computing")]
    [TestCase("Writing")]
    public void AMeshShader_ReadsTheBuffer_WrittenJustBefore(string writing)
    {
        const uint groups = 256;
        using var levels = Buffer.New(_device, groups * 64 * 16, BufferUsageFlags.StorageBuffer,
            BufferMemoryUsage.ReadFromGpu);
        _effect.Parameters["Levels"].SetResource(levels);
        _effect.Parameters["Written"].SetResource(levels);
        _effect.Parameters["Last"].SetValue(groups * 64 - 1);

        var pixels = Draw(writing, () =>
        {
            if (writing == "Computing")
            {
                _device.Dispatch(groups);
            }
            else
            {
                _device.BeginRendering(new RenderingDescription
                {
                    Colors = new IRenderTarget[] { _target }, ColorLoad = LoadAction.Clear, ClearColor = Colors.Black
                });
                _device.DrawMeshTasks(groups);
                _device.EndRendering();
                _device.BufferBarrier(levels, PipelineStages.PreRasterizationShaders, MemoryAccess.ShaderWrite,
                    PipelineStages.PreRasterizationShaders, MemoryAccess.ShaderRead);
                // The wait asked for is not this rendering's alone.
                _device.BeginRendering(new RenderingDescription
                {
                    Colors = new IRenderTarget[] { _target }, ColorLoad = LoadAction.Clear, ClearColor = Colors.Black
                });
                _device.EndRendering();
            }

            _device.BeginRendering(new RenderingDescription
            {
                Colors = new IRenderTarget[] { _target }, ColorLoad = LoadAction.Clear, ClearColor = Colors.Black
            });
            _effect.Techniques["FromBuffer"].Passes[0].Apply();
            _device.DrawMeshTasks(1);
            _device.EndRendering();
        });

        Assert.That(ReadColor(pixels, Side / 2, Side / 2), Is.EqualTo(Colors.White));
    }

    [Test]
    public void ADrawOfTheOtherKind_IsRefused()
    {
        Draw("Meshed", () => Assert.That(() => _device.Draw(3, 1),
            Throws.InvalidOperationException.With.Message.Contains("is a mesh pass")));
        Draw("Vertices", () => Assert.That(() => _device.DrawMeshTasks(1),
            Throws.InvalidOperationException.With.Message.Contains("no mesh shader")));
    }

    [Test]
    public void NoGroups_DrawNothing_AndMoreThanTheCardLaunches_AreRefused()
    {
        var pixels = Draw("Meshed", () =>
        {
            _device.DrawMeshTasks(0);
            _device.DrawMeshTasks(1, 0);
            Assert.That(() => _device.DrawMeshTasks(uint.MaxValue), Throws.InstanceOf<ArgumentOutOfRangeException>());
            // As many as 64 bits count to nothing.
            Assert.That(() => _device.DrawMeshTasks(1u << 22, 1u << 21, 1u << 21),
                Throws.InstanceOf<ArgumentOutOfRangeException>());
        });

        Assert.That(ReadBlue(pixels, 0, 0), Is.Zero);
    }

    [Test]
    public void ATessellatedPass_IsRefusedByName()
    {
        using var effect = Compile(Tessellated);

        Assert.That(effect.Techniques[0].Passes[0].Apply,
            Throws.InstanceOf<NotSupportedException>().With.Message.Contains("no tessellation"));
    }

    private void SetCulling(CullMode culled)
    {
        _device.CullMode = culled;
        _device.FrontFace = WindingOrder.Clockwise;
    }

    private void Blend()
    {
        _device.ColorBlendEnabled = true;
        _device.ColorBlendEquation = ColorBlendEquations.Additive;
    }

    private byte[] Draw(string technique, Action record) => Draw(_target, technique, record);

    private byte[] Draw(RenderTarget target, string technique, Action record)
    {
        _device.SetRenderTargets(target);
        _device.ClearColor = Colors.Black;
        Assert.That(_device.BeginDraw(), Is.True);
        _device.SetVertexTypes();
        _device.PrimitiveTopology = PrimitiveType.TriangleList;
        _device.ColorBlendEnabled = false;
        _device.CullMode = CullMode.None;
        _effect.Techniques[technique].Passes[0].Apply();
        record();
        _device.EndDraw();
        _device.Submit();
        _device.FrameEnded();

        using var image = target.ResolveTexture.ToImage();
        var pixels = new byte[Side * Side * 4];
        Marshal.Copy(image.DataPointer, pixels, 0, pixels.Length);
        return pixels;
    }

    private static int ReadBlue(byte[] pixels, int column, int row) => ReadColor(pixels, column, row).B;

    private static Color ReadColor(byte[] pixels, int column, int row)
    {
        var at = (row * Side + column) * 4;
        return new Color(pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]);
    }

    private Effect Compile(string source)
    {
        var compiled = EffectCompiler.Compile(source, "Meshes.fx");
        Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));
        return new Effect(_device, compiled.EffectData);
    }
}
