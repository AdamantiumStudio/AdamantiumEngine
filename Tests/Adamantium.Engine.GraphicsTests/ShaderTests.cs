using System;
using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using NUnit.Framework;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A device makes, binds and destroys a shader described in the engine's own types, and only its own.</summary>
[TestFixture]
public class ShaderTests
{
    private const string Source = """
        [numthreads(1, 1, 1)]
        void Idle(uint3 id : SV_DispatchThreadID) { }
        technique T { pass P { ComputeShader = Idle; } }
        """;

    [TearDown]
    public void ReleaseDevices() => GpuFixture.ReleaseRenderDevices();

    [Test]
    public void AComputeShader_IsMadeBoundAndDestroyed()
    {
        var device = GpuFixture.CreateRenderDevice();
        var shader = device.CreateShader(DescriptionOfIdle());

        var commands = device.BeginSingleTimeCommand();
        device.BindShaders(commands, [ShaderStages.Compute], [shader]);
        device.BindShader(commands, ShaderStages.Compute, null);
        device.EndSingleTimeCommand(commands);
        device.DestroyShader(shader);

        Assert.That(shader.Stage, Is.EqualTo(ShaderStages.Compute));
    }

    [Test]
    public void AShader_IsDestroyedOnlyOnce_AndOnlyByItsDevice()
    {
        var device = GpuFixture.CreateRenderDevice();
        var other = GpuFixture.CreateRenderDevice();
        var shader = device.CreateShader(DescriptionOfIdle());

        Assert.Throws<ArgumentException>(() => other.DestroyShader(shader), "another device's shader");
        device.DestroyShader(shader);
        Assert.Throws<ArgumentException>(() => device.DestroyShader(shader), "a shader destroyed already");
    }

    [Test]
    public void StagesAndShadersOfDifferentCounts_AreRefused()
    {
        var device = GpuFixture.CreateRenderDevice();
        var shader = device.CreateShader(DescriptionOfIdle());
        var commands = device.BeginSingleTimeCommand();

        Assert.Throws<ArgumentException>(() =>
            device.BindShaders(commands, [ShaderStages.Compute, ShaderStages.Vertex], [shader]));

        device.AbandonSingleTimeCommand(commands);
        device.DestroyShader(shader);
    }

    private static ShaderDescription DescriptionOfIdle()
    {
        var compiled = EffectCompiler.Compile(Source, "Idle.fx");
        Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));
        var idle = compiled.EffectData.Shaders.Find(shader => shader.Stage == EffectStage.Compute);
        return new ShaderDescription
        {
            Stage = ShaderStages.Compute,
            Code = idle.Bytecode,
            EntryPoint = idle.EntryPoint,
            Name = "ShaderTests.Idle"
        };
    }
}
