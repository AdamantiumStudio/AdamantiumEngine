using Adamantium.EffectsCompiler;
using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using Adamantium.Mathematics;
using NUnit.Framework;
using Buffer = Adamantium.Graphics.Buffer;

namespace Adamantium.Engine.MetalTests;

/// <summary>Compute shaders on Metal, and what it would do silently wrong or end the process over.</summary>
[TestFixture]
public class ComputeTests
{
    private IMainGraphicsDevice _metal;
    private IGraphicsDevice _device;

    [SetUp]
    public void OpenCard()
    {
        _metal = Cards.OpenMetal();
        _device = _metal.CreateRenderDevice();
    }

    [TearDown]
    public void CloseCard() => _metal?.Dispose();

    // The parameters have the offsets of SPIR-V, where Metal's own layout would differ.
    [Test]
    public void Constants_ReachTheShader_WhereSpirvPutsThem()
    {
        using var effect = Compile("""
            float2 First;
            float3 Second;
            float2 Third[3];
            float Fourth;
            RWStructuredBuffer<float> Out;
            [numthreads(1, 1, 1)]
            void CS()
            {
                Out[0] = First.y;
                Out[1] = Second.x;
                Out[2] = Second.z;
                Out[3] = Third[1].x;
                Out[4] = Third[2].y;
                Out[5] = Fourth;
            }
            technique T { pass { ComputeShader = CS; } }
            """);
        using var output = MakeStorage(6);
        effect.Parameters["First"].SetValue(new Vector2<float>(1, 2));
        effect.Parameters["Second"].SetValue(new Vector3<float>(3, 4, 5));
        effect.Parameters["Third"].SetValue<Vector2<float>>([new(6, 7), new(8, 9), new(10, 11)]);
        effect.Parameters["Fourth"].SetValue(12f);
        effect.Parameters["Out"].SetResource(output);

        Run(() =>
        {
            effect.Techniques[0].Passes[0].Apply();
            _device.Dispatch(1);
        });

        Assert.That(output.GetData<float>(), Is.EqualTo(new float[] { 2, 3, 5, 8, 11, 12 }));
    }

    // Metal 4 orders nothing itself, and is told the size of a group as it dispatches.
    [Test]
    public void ADispatch_ReadsWhatTheOneBeforeItWrote_InGroupsOfTheShadersSize()
    {
        using var effect = Compile("""
            RWStructuredBuffer<uint> Values;
            uint Step;
            [numthreads(4, 2, 2)]
            void CS(uint3 id : SV_DispatchThreadID, uint index : SV_GroupIndex)
            {
                uint place = id.x + 8 * (id.y + 2 * id.z);
                Values[place] = Values[place] * 2 + Step + (index >= 16 ? 1000 : 0);
            }
            technique T { pass { ComputeShader = CS; } }
            """);
        using var values = MakeStorage(32);
        values.SetData(new uint[32]);
        effect.Parameters["Values"].SetResource(values);

        Run(() =>
        {
            for (var step = 1u; step <= 10; step++)
            {
                effect.Parameters["Step"].SetValue(step);
                effect.Techniques[0].Passes[0].Apply();
                _device.Dispatch(2);
            }
        });

        // v = 2v + step, ten times from 0.
        Assert.That(values.GetData<uint>(), Is.All.EqualTo(2036u));
    }

    // Another thread may let go of what is retired while work aside is recorded; Metal keeps no pipeline for the card.
    [Test]
    public void AnEffectLetGoOfWhileWorkAsideIsRecorded_IsThereUntilItIsDone()
    {
        var effect = Compile("""
            RWStructuredBuffer<uint> Values;
            [numthreads(1, 1, 1)]
            void CS() { Values[0] = 5; }
            technique T { pass { ComputeShader = CS; } }
            """);
        using var values = MakeStorage(1);
        effect.Parameters["Values"].SetResource(values);

        Run(() =>
        {
            effect.Techniques[0].Passes[0].Apply();
            _device.Dispatch(1);
            Assert.That(_device.HasNoFramesInFlight, Is.False);
            effect.Dispose();
            _metal.ReleaseRetired();
        });

        Assert.That(values.GetData<uint>(), Is.All.EqualTo(5u));
        Assert.That(_metal.IsLost, Is.False);
    }

    [Test]
    public void AnEffectWithoutSpirv_IsRefusedByName()
    {
        using var effect = Compile("""
            RWStructuredBuffer<uint> Values;
            [numthreads(1, 1, 1)]
            void CS() { Values[0] = 1; }
            technique Fill { pass { ComputeShader = CS; } }
            """, EffectTargets.Wgsl);

        Assert.That(() => Run(() => effect.Techniques[0].Passes[0].Apply()),
            Throws.InstanceOf<NotSupportedException>().With.Message.Contains("AdamantiumShaderTargets"));
    }

    // Written into one expression the index lands on the wrong pointer, and Metal does not compile it.
    [Test]
    public void APointer_ReadThroughAnother_IsIndexedInItsOwnPlace()
    {
        using var effect = Compile("""
            struct Record { float2* Points; };
            Record* Records;
            uint Number;
            RWStructuredBuffer<float2> Out;
            [numthreads(1, 1, 1)]
            void CS()
            {
                Record record = Records[Number];
                float2* points = record.Points;
                Out[0] = points[0];
                Out[1] = points[2];
            }
            technique T { pass { ComputeShader = CS; } }
            """);

        Assert.That(() => Run(effect.Techniques[0].Passes[0].Apply), Throws.Nothing);
    }

    // The name a local has in the effect hides Metal's function.
    [Test]
    public void ALocalNamedAsAFunctionOfMetal_LeavesTheFunctionCallable()
    {
        using var effect = Compile("""
            float Side;
            RWStructuredBuffer<float> Out;
            [numthreads(1, 1, 1)]
            void CS()
            {
                float step = 1.0f / Side;
                float mix = Side * 3;
                Out[0] = step;
                Out[1] = lerp(step, mix, 0.5f);
                Out[2] = smoothstep(0, mix, Side);
                Out[3] = ::step(step, Side);
            }
            technique T { pass { ComputeShader = CS; } }
            """);
        using var output = MakeStorage(4);
        effect.Parameters["Side"].SetValue(2f);
        effect.Parameters["Out"].SetResource(output);

        Run(() =>
        {
            effect.Techniques[0].Passes[0].Apply();
            _device.Dispatch(1);
        });

        Assert.That(output.GetData<float>(), Is.EqualTo(new[] { 0.5f, 3.25f, 7 / 27f, 1 }).Within(1e-4f));
    }

    [Test]
    public void AConstantToBeSpecialized_HasItsDefault()
    {
        using var effect = Compile("""
            [vk::constant_id(1)] const uint Value = 7;
            RWStructuredBuffer<uint> Values;
            [numthreads(1, 1, 1)]
            void CS() { Values[0] = Value; }
            technique T { pass { ComputeShader = CS; } }
            """);
        using var values = MakeStorage(1);
        effect.Parameters["Values"].SetResource(values);

        Run(() =>
        {
            effect.Techniques[0].Passes[0].Apply();
            _device.Dispatch(1);
        });

        Assert.That(values.GetData<uint>(), Is.All.EqualTo(7u));
    }

    [Test]
    public void APassMetalCannotRun_IsRefusedByName_AndLeavesTheOthers()
    {
        using var effect = Compile("""
            RWStructuredBuffer<uint> Values;
            [numthreads(1, 1, 1)]
            void Fill() { Values[0] = 5; }
            [numthreads(1, 1, 1)]
            void Ask() { uint count, stride; Values.GetDimensions(count, stride); Values[0] = count; }
            technique Good { pass { ComputeShader = Fill; } }
            technique Asking { pass { ComputeShader = Ask; } }
            """);
        using var values = MakeStorage(1);
        effect.Parameters["Values"].SetResource(values);

        Assert.That(() => Run(() => effect.Techniques["Asking"].Passes[0].Apply()),
            Throws.InstanceOf<NotSupportedException>().With.Message.Contains("Asking").And.Message.Contains("how long"));
        Run(() =>
        {
            effect.Techniques["Good"].Passes[0].Apply();
            _device.Dispatch(1);
        });

        Assert.That(values.GetData<uint>(), Is.All.EqualTo(5u));
    }

    [Test]
    public void MoreSamplersThanMetalTakes_AreRefusedByName()
    {
        var names = Enumerable.Range(0, 17).Select(i => $"Sampler{i}").ToArray();
        using var effect = Compile($$"""
            Texture2D Image;
            {{string.Concat(names.Select(name => $"SamplerState {name};"))}}
            RWStructuredBuffer<float> Out;
            [numthreads(1, 1, 1)]
            void CS() { Out[0] = {{string.Join("+", names.Select(name => $"Image.SampleLevel({name}, 0, 0).x"))}}; }
            technique Many { pass { ComputeShader = CS; } }
            """);

        Assert.That(() => Run(() => effect.Techniques[0].Passes[0].Apply()),
            Throws.InstanceOf<NotSupportedException>().With.Message.Contains("17 samplers"));
    }

    [Test]
    public void IndirectCommands_OffTheirBoundaryOrPastTheBuffer_AreRefused()
    {
        using var commands = Buffer.New(_device, 64, BufferUsageFlags.IndirectBuffer);

        Assert.Multiple(() =>
        {
            Assert.That(() => _device.DrawIndirect(commands, 2, 1), Throws.ArgumentException);
            Assert.That(() => _device.DrawIndirect(commands, 0, 2, 12), Throws.ArgumentException);
            Assert.That(() => _device.DrawIndirect(commands, 16, 4), Throws.ArgumentException);
            Assert.That(() => _device.DrawIndirect(commands, 0, 0), Throws.Nothing);
        });
    }

    private Effect Compile(string source, EffectTargets targets = EffectTargets.Spirv)
    {
        var compiled = EffectCompiler.Compile(source, "Compute.fx", targets: targets);
        Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));
        return new Effect(_device, compiled.EffectData);
    }

    // Values of four bytes each.
    private IBuffer MakeStorage(int count) =>
        Buffer.New(_device, (ulong)(count * sizeof(uint)), BufferUsageFlags.StorageBuffer,
            BufferMemoryUsage.ReadFromGpu);

    private void Run(Action record)
    {
        _device.SubmitCompute(record);
        _device.DeviceWaitIdle();
    }
}
