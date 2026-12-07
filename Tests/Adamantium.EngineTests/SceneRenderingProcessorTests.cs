using Adamantium.Engine.EntityServices;
using Adamantium.EngineTests;
using NUnit.Framework;

// What this assembly brings to a game's scenes: one processor named twice, and a type that is no processor.
[assembly: SceneRenderingProcessor(typeof(SceneRenderingProcessorTests.NamedProcessor))]
[assembly: SceneRenderingProcessor(typeof(SceneRenderingProcessorTests.NamedProcessor))]
[assembly: SceneRenderingProcessor(typeof(SceneRenderingProcessorTests))]

namespace Adamantium.EngineTests;

/// <summary>The processors a library names on its assembly, found in the game's code given and in what it refers to.
/// </summary>
[TestFixture]
public class SceneRenderingProcessorTests
{
    /// <summary>A processor this assembly names.</summary>
    public sealed class NamedProcessor : RenderingProcessor
    {
    }

    [Test]
    public void TheCode_NamesItsProcessorOnce_AndNoTypeThatIsNone()
    {
        var found = SceneRenderingProcessorAttribute.FindProcessors([typeof(SceneRenderingProcessorTests).Assembly]);

        Assert.That(found, Is.EqualTo(new[] { typeof(NamedProcessor) }));
    }

    [Test]
    public void CodeThatNamesNone_BringsNone()
    {
        var found = SceneRenderingProcessorAttribute.FindProcessors([typeof(RenderingProcessor).Assembly]);

        Assert.That(found, Is.Empty);
    }
}
