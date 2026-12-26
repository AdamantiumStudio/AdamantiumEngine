namespace Adamantium.Pulsar.Mixing;

/// <summary>What voices and other buses are added into, on the way to its parent.</summary>
internal struct Bus
{
    /// <summary>-1 for the master.</summary>
    public int Parent;

    public Ramp Volume;
    public bool Muted;
    public bool Solo;
    public bool Paused;
    public bool Removing;

    /// <summary>The gain its last block ended with.</summary>
    public float Gain;

    public float[] Samples;
    public bool HasSamples;

    /// <summary>It had in the block before: its gain is moved evenly. With nothing heard, it may jump.</summary>
    public bool HadSamples;

    /// <summary>With its parents': how loud what goes into it is in the end.</summary>
    public float Loudness;

    /// <summary>It or a parent is.</summary>
    public bool IsPaused;

    /// <summary>It or a parent is, or none at all.</summary>
    public bool IsSolo;

    /// <summary>It is <see cref="IsSolo"/> or a child is: what its processor makes of its own is heard.</summary>
    public bool IsHeard;

    /// <summary>Where its frames are stored before its volume; null where they are not.</summary>
    public PlayedFrames Played;

    public RecordedFrames Recorded;

    /// <summary>It or a parent keeps its frames: what plays through it is mixed however quiet it is heard.</summary>
    public bool KeepsFrames;

    /// <summary>What works on its sound before its volume, or null.</summary>
    public IBusProcessor Processor;

    /// <summary>Which setting on the bus <see cref="Processor"/> came with.</summary>
    public int ProcessorSet;
}
