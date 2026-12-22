using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Adamantium.EffectsCompiler;
using NUnit.Framework;

namespace Adamantium.Engine.CompilerTests;

/// <summary>An effect compiled for Metal: each shader Metal has a stage for carries its text beside the SPIR-V, the
/// source sees <c>ADAMANTIUM_METAL</c>, and the parameters come from the SPIR-V either way.</summary>
[TestFixture]
public class MetalTargetTests
{
    private const string Source = """
        float4 Tint;

        #ifdef ADAMANTIUM_METAL
        float4 Shade() { return Tint * 0.25; }
        #else
        float4 Shade() { return Tint; }
        #endif

        [shader("vertex")]
        float4 VS(in float4 position : POSITION) : SV_POSITION
        {
            if (position.x > 2) return float4(0, 0, 0, 1);
            return position;
        }

        [shader("fragment")]
        float4 PS(in float4 position : SV_POSITION) : SV_Target0
        {
            return Shade();
        }

        technique Only
        {
            pass P0
            {
                VertexShader = VS;
                PixelShader = PS;
            }
        }
        """;

    // A vertex shader before a hull shader gives no position of its own.
    private const string Tessellated = """
        struct Corner { float4 Place : PLACE; };
        struct Factors { float Edges[3] : SV_TessFactor; float Inside : SV_InsideTessFactor; };

        [shader("vertex")]
        Corner VS(in float4 position : POSITION) { Corner corner; corner.Place = position; return corner; }

        #ifndef HIDDEN
        Factors PatchFactors(InputPatch<Corner, 3> patch)
        {
            Factors factors;
            factors.Edges[0] = factors.Edges[1] = factors.Edges[2] = factors.Inside = 2;
            return factors;
        }

        [shader("hull")]
        [domain("tri")]
        [partitioning("integer")]
        [outputtopology("triangle_cw")]
        [outputcontrolpoints(3)]
        [patchconstantfunc("PatchFactors")]
        Corner HS(InputPatch<Corner, 3> patch, uint i : SV_OutputControlPointID) { return patch[i]; }

        [shader("domain")]
        [domain("tri")]
        float4 DS(Factors factors, float3 at : SV_DomainLocation, const OutputPatch<Corner, 3> patch) : SV_POSITION
        {
            return patch[0].Place * at.x + patch[1].Place * at.y + patch[2].Place * at.z;
        }
        #endif

        [shader("fragment")]
        float4 PS() : SV_Target0 { return 1; }

        technique Only { pass P0 { VertexShader = VS; HullShader = HS; DomainShader = DS; PixelShader = PS; } }
        """;

    private static string SourcePath => Path.Combine(TestContext.CurrentContext.TestDirectory, "MetalTest.fx");

    [Test]
    public void ByDefault_NoShaderHasMetal()
    {
        var data = Compile(Source, EffectTargets.Spirv);

        Assert.That(data.Shaders.Select(shader => shader.Metal), Is.All.Null);
    }

    [Test]
    public void BothTargets_GiveEachShaderSpirvAndMetal()
    {
        var data = Compile(Source, EffectTargets.Spirv | EffectTargets.Metal);

        var vertex = Find(data, EffectStage.Vertex);
        var pixel = Find(data, EffectStage.Pixel);
        Assert.That(vertex.Bytecode, Is.Not.Null);
        Assert.That(vertex.Metal, Does.Contain("[[vertex]]").And.Contain(" VS("));
        Assert.That(pixel.Metal, Does.Contain("[[fragment]]").And.Contain(" PS(").And.Contain("0.25"));
        Assert.That(pixel.Metal.IndexOf('\0'), Is.EqualTo(-1));
        Assert.That(pixel.Wgsl, Is.Null);
    }

    [Test]
    public void AVertexShadersPosition_IsTurnedOver_WhereverItReturns()
    {
        var data = Compile(Source, EffectTargets.Metal);

        var vertex = Find(data, EffectStage.Vertex).Metal;
        Assert.That(Regex.Matches(vertex, @"return adamantiumTurnPosition\("), Has.Count.EqualTo(2));
        Assert.That(vertex, Does.Match(@"given\.(\w+)\.y = -given\.\1\.y;"));
        Assert.That(Find(data, EffectStage.Pixel).Metal, Does.Not.Contain("adamantiumTurnPosition"));
    }

    [Test]
    public void MetalOnly_DropsTheSpirvButStillReflectsTheParameters()
    {
        var pixel = Find(Compile(Source, EffectTargets.Metal), EffectStage.Pixel);

        Assert.That(pixel.Bytecode, Is.Null);
        Assert.That(pixel.Metal, Does.Contain(" PS("));
        Assert.That(pixel.ConstantBuffers.SelectMany(buffer => buffer.Parameters).Select(parameter => parameter.Name),
            Does.Contain("Tint"));
    }

    [Test]
    public void AComputeShader_KeepsTheSizeOfItsGroups()
    {
        var data = Compile("""
            RWStructuredBuffer<uint> Out;
            [numthreads(8, 4, 2)]
            void CS(uint3 id : SV_DispatchThreadID) { Out[id.x] = id.y; }
            technique Only { pass { ComputeShader = CS; } }
            """, EffectTargets.Metal);

        Assert.That(Find(data, EffectStage.Compute).GroupSize, Is.EqualTo(new uint[] { 8, 4, 2 }));
        Assert.That(Find(Compile(Source, EffectTargets.Metal), EffectStage.Pixel).GroupSize, Is.Empty);
    }

    [Test]
    public void TheSizeOfAGroup_IsKeptByTheEffectsFile()
    {
        var data = Compile("""
            RWStructuredBuffer<uint> Out;
            [numthreads(8, 4, 2)]
            void CS(uint3 id : SV_DispatchThreadID) { Out[id.x] = id.y; }
            technique Only { pass { ComputeShader = CS; } }
            """, EffectTargets.Metal);
        using var file = new MemoryStream();
        data.Save(file);
        file.Position = 0;

        var read = Find(EffectData.Load(file), EffectStage.Compute);

        Assert.That(read.GroupSize, Is.EqualTo(new uint[] { 8, 4, 2 }));
        Assert.That(read.Metal, Is.EqualTo(Find(data, EffectStage.Compute).Metal));
    }

    [Test]
    public void StagesMetalHasNot_HiddenFromIt_LeaveTheOthersCompiled()
    {
        var data = Compile(Tessellated.Replace("HIDDEN", "ADAMANTIUM_METAL"), EffectTargets.Spirv | EffectTargets.Metal);

        Assert.Multiple(() =>
        {
            Assert.That(Find(data, EffectStage.Hull).Metal, Is.Null);
            Assert.That(Find(data, EffectStage.Hull).Bytecode, Is.Not.Null);
            Assert.That(Find(data, EffectStage.Domain).Metal, Is.Null);
            Assert.That(Find(data, EffectStage.Vertex).Metal, Does.Contain("[[vertex]]"));
        });
    }

    [Test]
    public void CodeThatMetalCannotHold_IsAnErrorThatNamesMetal()
    {
        var result = EffectCompiler.Compile(Tessellated, SourcePath, targets: EffectTargets.Spirv | EffectTargets.Metal);

        Assert.That(result.HasErrors, Is.True);
        Assert.That(string.Join(Environment.NewLine, result.Logger.Messages), Does.Contain("Metal: "));
    }

    private static EffectData Compile(string source, EffectTargets targets)
    {
        var result = EffectCompiler.Compile(source, SourcePath, targets: targets);
        Assert.That(result.HasErrors, Is.False,
            $"failed to compile:{Environment.NewLine}{string.Join(Environment.NewLine, result.Logger.Messages)}");
        return result.EffectData;
    }

    private static EffectData.Shader Find(EffectData data, EffectStage stage) =>
        data.Shaders.Single(shader => shader.Stage == stage);
}
