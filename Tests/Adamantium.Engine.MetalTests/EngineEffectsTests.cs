using Adamantium.EffectsCompiler;
using Adamantium.Graphics.Core;
using Adamantium.Graphics.Core.EffectsFramework;
using NUnit.Framework;

namespace Adamantium.Engine.MetalTests;

/// <summary>The engine's own effects as they are written: Metal's compiler takes every shader it has a stage for.</summary>
[TestFixture]
public class EngineEffectsTests
{
    private IMainGraphicsDevice _metal;
    private IGraphicsDevice _device;

    [OneTimeSetUp]
    public void OpenCard()
    {
        _metal = Cards.OpenMetal();
        _device = _metal.CreateRenderDevice();
    }

    [OneTimeTearDown]
    public void CloseCard() => _metal?.Dispose();

    [TestCaseSource(nameof(FindEffects))]
    public void EveryVertexPixelAndComputeShader_IsCompiledByMetal(string file)
    {
        var compiled = EffectCompiler.Compile(File.ReadAllText(file).TrimStart('\uFEFF'), file);
        Assert.That(compiled.HasErrors, Is.False, string.Join("\n", compiled.Logger.Messages));
        using var effect = new Effect(_device, compiled.EffectData);

        _device.SubmitCompute(() => Assert.Multiple(() =>
        {
            foreach (var technique in compiled.EffectData.Description.Techniques)
            {
                foreach (var pass in technique.Passes.Where(IsForMetal))
                {
                    Assert.That(effect.Techniques[technique.Name].Passes[pass.Name].Apply, Throws.Nothing,
                        $"{technique.Name}.{pass.Name}");
                    if (pass.Stages.Exists(link => link.Stage is EffectStage.Compute))
                    {
                        // Of no groups: for the pipeline alone, which the first dispatch makes.
                        Assert.That(() => _device.Dispatch(0, 0, 0), Throws.Nothing, $"{technique.Name}.{pass.Name}");
                    }
                }
            }
        }));
        _device.DeviceWaitIdle();
    }

    private static bool IsForMetal(EffectData.Pass pass) => pass.HitGroups.Count == 0 &&
        pass.Stages.TrueForAll(link => link.Stage is EffectStage.Vertex or EffectStage.Pixel or EffectStage.Compute);

    private static IEnumerable<TestCaseData> FindEffects()
    {
        var folder = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (!File.Exists(Path.Combine(folder.FullName, "AdamantiumEngine.sln")))
        {
            folder = folder.Parent;
        }

        return Directory.GetFiles(Path.Combine(folder.FullName, "Adamantium.FX"), "*.fx").Order()
            .Select(file => new TestCaseData(file).SetArgDisplayNames(Path.GetFileNameWithoutExtension(file)));
    }
}
