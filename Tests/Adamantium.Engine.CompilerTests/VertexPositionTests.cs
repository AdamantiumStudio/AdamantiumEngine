using System;
using System.IO;
using System.Linq;
using Adamantium.EffectsCompiler;
using NUnit.Framework;

namespace Adamantium.Engine.CompilerTests;

/// <summary>A vertex shader's position is marked invariant in its SPIR-V, whatever way the shader gives it, so two passes
/// that place a mesh alike agree on its depth; other stages are left as they are.</summary>
[TestFixture]
public class VertexPositionTests
{
    private const uint OpDecorate = 71;
    private const uint OpMemberDecorate = 72;
    private const uint Invariant = 18;

    private const string Technique = """

        [shader("fragment")]
        float4 PS() : SV_Target0
        {
            return 1;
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

    private const string Returned = """
        [shader("vertex")]
        float4 VS(float4 position : POSITION) : SV_POSITION
        {
            return position;
        }
        """;

    private const string InAStruct = """
        struct PLACED
        {
            float2 uv : TEXCOORD0;
            float4 position : SV_POSITION;
        };

        [shader("vertex")]
        PLACED VS(float4 position : POSITION)
        {
            PLACED output;
            output.uv = position.xy;
            output.position = position;
            return output;
        }
        """;

    [TestCase(Returned)]
    [TestCase(InAStruct)]
    public void AVertexShadersPosition_IsInvariant(string vertexShader)
    {
        var path = Path.Combine(TestContext.CurrentContext.TestDirectory, "VertexPositionTest.fx");

        var result = EffectCompiler.Compile(vertexShader + Technique, path);

        Assert.That(result.HasErrors, Is.False,
            $"failed to compile:{Environment.NewLine}{string.Join(Environment.NewLine, result.Logger.Messages)}");
        var marks = result.EffectData.Shaders.ToDictionary(shader => shader.EntryPoint, shader => InvariantMarks(shader.Bytecode));
        Assert.Multiple(() =>
        {
            Assert.That(marks["VS"], Is.EqualTo(1), "the vertex shader's position");
            Assert.That(marks["PS"], Is.Zero, "nothing of the pixel shader's");
        });
    }

    // Walks the whole module, so one whose instructions no longer follow one another fails here.
    private static int InvariantMarks(byte[] bytecode)
    {
        var marks = 0;
        for (var at = 20; at < bytecode.Length;)
        {
            var word = BitConverter.ToUInt32(bytecode, at);
            var length = (int)(word >> 16);
            Assert.That(length, Is.GreaterThan(0), "a broken instruction");
            at += length * sizeof(uint);
            if ((word & 0xFFFF) is OpDecorate or OpMemberDecorate
                && BitConverter.ToUInt32(bytecode, at - sizeof(uint)) == Invariant)
            {
                marks++;
            }
        }

        return marks;
    }
}
