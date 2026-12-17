namespace Adamantium.Pulsar.Mixing;

/// <summary>A voice's way into a bus beside its own.</summary>
internal struct BusSend
{
    public int Bus;

    /// <summary>What <see cref="Bus"/> becomes once it is quiet there.</summary>
    public int NextBus;

    public float Volume;

    /// <summary>The gain its last block ended with.</summary>
    public float Gain;
}
