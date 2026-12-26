namespace Adamantium.Pulsar;

public sealed class AudioEngineSettings
{
    /// <summary>How many voices there can be, heard or not.</summary>
    public int Voices { get; init; } = 1024;

    /// <summary>How many of them are heard at a time. The rest go on unheard, and are heard from where they got to.</summary>
    public int AudibleVoices { get; init; } = 64;

    /// <summary>How many buses there can be, the master among them.</summary>
    public int Buses { get; init; } = 64;

    /// <summary>How many threads read streamed sounds ahead of their voices, started as voices need them. A storage that
    /// is slow to answer holds up only the thread reading it; the others keep reading the other sounds. With 0 they are
    /// read on the output's thread as it needs them, as always in a browser, which has no threads.</summary>
    public int StreamThreads { get; init; } = 4;

    /// <summary>In meters a second, for the Doppler shift: air's.</summary>
    public float SpeedOfSound { get; init; } = 343;
}
