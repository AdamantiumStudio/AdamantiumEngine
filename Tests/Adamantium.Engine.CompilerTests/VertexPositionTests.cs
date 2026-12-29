using System;
using System.IO;
using System.Linq;
using Adamantium.EffectsCompiler;
using NUnit.Framework;

namespace Adamantium.Engine.CompilerTests;

/// <summary>The passes that draw a scene's meshes mark the position they give invariant in their SPIR-V, so the depth one
/// leaves is the depth another tests against.</summary>
[TestFixture]
public class VertexPositionTests
{
    private const uint OpDecorate = 71;
    private const uint OpMemberDecorate = 72;
    private const uint Invariant = 18;

    [Test]
    public void AScenesMeshes_ArePlacedInvariant_ByEveryPass()
    {
        var file = FindForwardPlusEffect();

        var result = EffectCompiler.Compile(File.ReadAllText(file).TrimStart('\uFEFF'), file);

        Assert.That(result.HasErrors, Is.False,
            $"failed to compile:{Environment.NewLine}{string.Join(Environment.NewLine, result.Logger.Messages)}");
        var marks = result.EffectData.Shaders.ToLookup(shader => shader.EntryPoint, shader => InvariantMarks(shader.Bytecode));
        Assert.Multiple(() =>
        {
            foreach (var vertexShader in new[] { "Depth_VS", "DepthSkinned_VS", "Lit_VS", "LitSkinned_VS" })
            {
                Assert.That(marks[vertexShader], Is.Not.Empty.And.All.EqualTo(1), vertexShader);
            }

            Assert.That(marks["PBROpaque_PS"], Is.Not.Empty.And.All.Zero, "a pixel shader gives no position");
        });
    }

    private static string FindForwardPlusEffect()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "AdamantiumEngine.sln")))
        {
            folder = folder.Parent;
        }

        return Path.Combine(folder.FullName, "Adamantium.FX", "ForwardPlusEffect.fx");
    }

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
