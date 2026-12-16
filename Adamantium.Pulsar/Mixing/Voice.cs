namespace Adamantium.Pulsar.Mixing;

/// <summary>A sound being played.</summary>
internal struct Voice
{
    /// <summary>What it plays, or null for a <see cref="Stream"/> or a <see cref="Generator"/>.</summary>
    public SoundData Sound;

    public SoundStream Stream;

    /// <summary>Of a generated sound: the sound, and what makes its samples.</summary>
    public GeneratedSound Generated;

    public ISoundGenerator Generator;
    public int Bus;
    public int Priority;
    public bool Loops;
    public bool Paused;
    public bool Stopping;
    public bool Started;
    public bool Ended;

    /// <summary>Its stream was not read far enough.</summary>
    public bool Starved;

    /// <summary>Whether it is among those heard.</summary>
    public bool Selected;

    /// <summary>What it begins by is there: one answer for a block, or it would begin unheard.</summary>
    public bool IsReady;

    public float Pitch;

    /// <summary>What plays it at a speed of its own, at its pitch; null for one never played so.</summary>
    public TimeStretch Stretch;

    public float Pan;
    public Ramp Volume;
    public Ramp Fade;
    public long StartFrame;

    /// <summary>In the sound: frames, and 32 bits of their fraction.</summary>
    public long Position;

    /// <summary>It went round its loop: what is before the loop's start is its end.</summary>
    public bool HasLooped;

    /// <summary>Placed in space: its <see cref="VoiceSpace"/> is in the mixer's, at its slot.</summary>
    public bool IsSpatial;

    /// <summary>Of its place, for this block: how loud, and where across.</summary>
    public float SpaceGain;

    public float SpacePan;

    public bool IsSpatialized;

    public bool IsPanned;

    public bool IsRingingOut;

    /// <summary>What its pitch is shifted by; 1 for one not in space.</summary>
    public Ramp Doppler;

    /// <summary>The gains its last block ended with.</summary>
    public float Left;

    public float Right;

    public readonly AudioFormat Format => Stream?.Format ?? Generated?.Format ?? Sound.Format;

    public readonly float[] Downmix => Stream != null ? Stream.Downmix : Generated != null ? Generated.Downmix : Sound.Downmix;
}
