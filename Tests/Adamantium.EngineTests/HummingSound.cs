using Adamantium.Pulsar;

namespace Adamantium.EngineTests;

/// <summary>A generated sound of a steady hum: each voice's generator makes every sample <c>value</c>.</summary>
internal sealed class HummingSound(float value) : GeneratedSound(AudioFormat.Default)
{
    public int Started { get; private set; }

    protected override ISoundGenerator Start(AudioEngine engine)
    {
        Started++;
        return new HumGenerator(value);
    }
}
