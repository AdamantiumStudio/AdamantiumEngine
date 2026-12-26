namespace Adamantium.Pulsar.Mixing;

/// <summary>What the game asks of the mixer.</summary>
internal struct Command
{
    public CommandKind Kind;

    /// <summary>The slot of the voice or bus.</summary>
    public int Slot;

    /// <summary>The voice's bus, or the bus's parent.</summary>
    public int Bus;

    public float Value;

    public bool Flag;

    /// <summary>How long it takes.</summary>
    public long Frames;

    /// <summary>What to play, or null for a <see cref="Stream"/> or a <see cref="Generator"/>.</summary>
    public SoundData Sound;

    public SoundStream Stream;

    /// <summary>Of a generated sound: the sound, and what makes its samples for the voice.</summary>
    public GeneratedSound Generated;

    public ISoundGenerator Generator;

    /// <summary>The frame of the sound it begins at.</summary>
    public int From;

    public VoiceSettings Settings;

    public VoicePlace Place;

    public VoiceSends Sends;

    public Listener Listener;

    /// <summary>Where a bus's frames are stored.</summary>
    public PlayedFrames Played;

    public RecordedFrames Recorded;

    /// <summary>What works on a bus's sound, or null for nothing.</summary>
    public IBusProcessor Processor;

    /// <summary>Which setting of a processor on its bus it is: told back with one taken off for throwing.</summary>
    public int ProcessorSet;

    public ISpatializer Spatializer;

    public int SpatializerSet;

    /// <summary>What plays the voice at its speed: its slot's, made off the output's thread.</summary>
    public TimeStretch Stretch;
}
