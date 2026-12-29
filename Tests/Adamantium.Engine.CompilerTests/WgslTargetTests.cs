using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Adamantium.EffectsCompiler;
using NUnit.Framework;

namespace Adamantium.Engine.CompilerTests;

/// <summary>An effect compiled for WebGPU: each shader carries WGSL beside its SPIR-V, the source sees
/// <c>ADAMANTIUM_WGSL</c>, and the parameters come from the SPIR-V either way.</summary>
[TestFixture]
public class WgslTargetTests
{
    private const string Source = """
        float4 Tint;

        #ifdef ADAMANTIUM_WGSL
        float4 Shade() { return Tint; }
        #else
        // WGSL has no 8-bit types, so this compiles for SPIR-V only. Constants would be worked out, leaving no bytes.
        float4 Shade() { uint8_t4 bytes = uint8_t4(Tint * 255); return Tint * float4(bytes); }
        #endif

        [shader("vertex")]
        float4 VS(in float4 position : POSITION) : SV_POSITION
        {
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

    private static string SourcePath => Path.Combine(TestContext.CurrentContext.TestDirectory, "WgslTest.fx");

    private static EffectData Compile(string source, EffectTargets targets)
    {
        var result = EffectCompiler.Compile(source, SourcePath, targets: targets);
        Assert.That(result.HasErrors, Is.False,
            $"failed to compile:{Environment.NewLine}{string.Join(Environment.NewLine, result.Logger.Messages)}");
        return result.EffectData;
    }

    [Test]
    public void ByDefault_NoShaderHasWgsl()
    {
        var data = Compile(Source, EffectTargets.Spirv);

        Assert.That(data.Shaders.Select(shader => shader.Wgsl), Is.All.Null);
        Assert.That(data.Shaders.Select(shader => shader.Bytecode), Is.All.Not.Null);
    }

    [Test]
    public void BothTargets_GiveEachShaderSpirvAndWgsl()
    {
        var data = Compile(Source, EffectTargets.Spirv | EffectTargets.Wgsl);

        var vertex = data.Shaders.Single(shader => shader.Stage == EffectStage.Vertex);
        var pixel = data.Shaders.Single(shader => shader.Stage == EffectStage.Pixel);
        Assert.That(vertex.Bytecode, Is.Not.Null);
        Assert.That(vertex.Wgsl, Does.Contain("@vertex").And.Contain("fn VS("));
        Assert.That(pixel.Wgsl, Does.Contain("@fragment").And.Contain("fn PS("));
        Assert.That(pixel.Wgsl.IndexOf('\0'), Is.EqualTo(-1));
    }

    [Test]
    public void Wgsl_AllowsDerivativesUnderABranch_AsSpirvDoes()
    {
        var data = Compile(Source, EffectTargets.Wgsl);

        Assert.That(data.Shaders.Select(shader => shader.Wgsl),
            Is.All.StartsWith("diagnostic(off, derivative_uniformity);\n"));
    }

    [Test]
    public void WhatAShaderReads_IsToldWithItsPlaceInWgsl_AfterATextureWithASamplerOfItsOwn()
    {
        const string source = """
            float4 Tint;
            Sampler2D Pair;
            Texture2DArray<uint> Layers;
            SamplerState One;
            Texture2D Plain;

            [shader("vertex")] float4 VS(float4 position : POSITION) : SV_POSITION { return position; }

            [shader("fragment")] float4 PairPS(float4 at : SV_POSITION) : SV_Target0 { return Pair.Sample(at.xy); }

            struct Two { float4 A : SV_Target0; float4 B : SV_Target1; };
            [shader("fragment")] Two OthersPS(float4 at : SV_POSITION)
            {
                Two two;
                two.A = Plain.Sample(One, at.xy) * Tint;
                two.B = Layers.Load(int4(0, 0, 1, 0));
                return two;
            }

            technique Only
            {
                pass Paired { VertexShader = VS; PixelShader = PairPS; }
                pass Others { VertexShader = VS; PixelShader = OthersPS; }
            }
            """;

        var data = Compile(source, EffectTargets.Wgsl);

        foreach (var shader in data.Shaders)
        {
            var written = Regex.Matches(shader.Wgsl, @"@binding\((\d+)\) @group\((\d+)\)")
                .Select(match => (uint.Parse(match.Groups[2].Value), uint.Parse(match.Groups[1].Value)));
            Assert.That(shader.WgslResources.Select(resource => (resource.Group, resource.Binding)),
                Is.EquivalentTo(written), shader.EntryPoint);
        }

        var pair = data.Shaders.Single(shader => shader.EntryPoint == "PairPS");
        var others = data.Shaders.Single(shader => shader.EntryPoint == "OthersPS");
        Assert.That(pair.WgslResources.Select(resource => (resource.Name, resource.Type)), Is.EqualTo(new[]
        {
            ("Pair", EffectParameterType.SampledImage2D), ("Pair", EffectParameterType.Sampler)
        }));
        var layers = others.WgslResources.Single(resource => resource.Name == "Layers");
        Assert.That((layers.IsArrayed, layers.Texel), Is.EqualTo((true, EffectParameterType.UInt)));
        Assert.That((pair.WgslColorCount, others.WgslColorCount), Is.EqualTo((1u, 2u)));
    }

    [Test]
    public void WgslOnly_DropsTheSpirvButStillReflectsTheParameters()
    {
        var pixel = Compile(Source, EffectTargets.Wgsl).Shaders.Single(shader => shader.Stage == EffectStage.Pixel);

        Assert.That(pixel.Bytecode, Is.Null);
        Assert.That(pixel.Level, Is.Null);
        Assert.That(pixel.Wgsl, Does.Contain("fn PS("));
        Assert.That(pixel.ConstantBuffers.SelectMany(buffer => buffer.Parameters).Select(parameter => parameter.Name),
            Does.Contain("Tint"));
    }

    [Test]
    public void CodeThatWgslCannotHold_IsAnErrorThatNamesWgsl()
    {
        var source = Source.Replace("#ifdef ADAMANTIUM_WGSL", "#ifdef NOT_DEFINED");

        var result = EffectCompiler.Compile(source, SourcePath, targets: EffectTargets.Spirv | EffectTargets.Wgsl);

        Assert.That(result.HasErrors, Is.True);
        Assert.That(string.Join(Environment.NewLine, result.Logger.Messages), Does.Contain("WGSL: "));
    }

    // Slang does not check the WGSL it writes: what WebGPU refuses is looked for in the text.
    [Test]
    public void TheEngineTextShader_IsWgslThatWebGpuTakes()
    {
        var result = EffectCompiler.CompileFromFile(
            Path.Combine(TestContext.CurrentContext.TestDirectory, "CompilerEffects", "Engine", "FontEffect.fx"),
            targets: EffectTargets.Spirv | EffectTargets.Wgsl);

        Assert.That(result.HasErrors, Is.False, string.Join(Environment.NewLine, result.Logger.Messages));
        foreach (var shader in result.EffectData.Shaders)
        {
            Assert.That(Regex.IsMatch(shader.Wgsl, @"ptr<(?!function,)"), Is.False, shader.Name + ": a T* pointer");
            Assert.That(Regex.IsMatch(shader.Wgsl, @"@interpolate\([a-z, ]+\)\s+(?!@location)\w+\s*:"), Is.False,
                shader.Name + ": a pixel input struct passed whole");
            var last = Regex.Matches(shader.Wgsl, @"@location\((\d+)\)").Max(match => int.Parse(match.Groups[1].Value));
            Assert.That(last, Is.LessThan(16), shader.Name + ": WebGPU promises 16 values between the stages");
        }
    }

    [Test]
    public void NoTarget_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => EffectCompiler.Compile(Source, SourcePath, targets: 0));
    }
}
