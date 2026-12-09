using Adamantium.Pulsar;

namespace Adamantium.EngineTests;

/// <summary>Makes every sample <c>value</c>, for ever.</summary>
internal sealed class HumGenerator(float value) : ISoundGenerator
{
    public bool Generate(AudioBlock block)
    {
        block.Samples.Fill(value);
        return true;
    }

    public void Dispose()
    {
    }
}
