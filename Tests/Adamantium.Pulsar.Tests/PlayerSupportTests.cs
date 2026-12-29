using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

/// <summary>What a player shows of a sound: its codec and tags, the frames just played, its waveform's peaks.</summary>
[TestFixture]
public class PlayerSupportTests
{
    // ffmpeg's: LIST INFO, Vorbis comments, OpusTags, ID3v2.3 (UTF-16) and v2.4 (UTF-8).
    [TestCase("tagged.wav", "WAV")]
    [TestCase("tagged.flac", "FLAC")]
    [TestCase("tagged.ogg", "Vorbis")]
    [TestCase("tagged.opus", "Opus")]
    [TestCase("tagged23.mp3", "MP3")]
    [TestCase("tagged24.mp3", "MP3")]
    public void TheTags_AreReadOfEachFormat(string name, string codec)
    {
        using var decoder = SoundFile.Open(new MemoryStream(Read(name)));

        Assert.That(decoder.Codec, Is.EqualTo(codec));
        Assert.That(decoder.Tags, Is.EqualTo(new SoundTags("Утро в лесу", "Pulsar Tests", "Звуки")));
    }

    // Of a list of files: what each is, its samples not read.
    [TestCase("tagged.wav", "WAV")]
    [TestCase("tagged.flac", "FLAC")]
    [TestCase("tagged.ogg", "Vorbis")]
    [TestCase("tagged.opus", "Opus")]
    [TestCase("tagged24.mp3", "MP3")]
    public void TheInfoOfAFile_IsReadWithoutItsSamples(string name, string codec)
    {
        var file = Read(name);
        var path = Path.Combine(Path.GetTempPath(), $"pulsar-{Guid.NewGuid():N}-{name}");
        File.WriteAllBytes(path, file);
        try
        {
            var info = SoundInfo.Read(path);

            Assert.That(info.Codec, Is.EqualTo(codec));
            Assert.That(info.Tags, Is.EqualTo(new SoundTags("Утро в лесу", "Pulsar Tests", "Звуки")));
            Assert.That(info.Duration.TotalMilliseconds, Is.EqualTo(100).Within(30));
            Assert.That(info.Bitrate, Is.EqualTo((int)Math.Round(file.Length * 8 / info.Duration.TotalSeconds)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void TheInfoOfNoSoundFile_IsNotRead()
    {
        Assert.Throws<InvalidDataException>(() => SoundInfo.Read(new SoundMemoryStorage([1, 2, 3, 4, 5, 6, 7, 8])));
    }

    [Test]
    public void AStreamedSound_SaysItsCodecAndTags()
    {
        var sound = StreamedSound.Open(new SoundMemoryStorage(Read("tagged.opus")));

        Assert.That(sound.Codec, Is.EqualTo("Opus"));
        Assert.That(sound.Tags.Title, Is.EqualTo("Утро в лесу"));
    }

    // An ID3v1 tag only, at the end.
    [Test]
    public void AnId3v1Tag_IsReadWhereThereIsNoOther()
    {
        var file = Read("tagged24.mp3");
        var start = 10 + (file[6] << 21 | file[7] << 14 | file[8] << 7 | file[9]);
        var tag = new byte[128];
        "TAG"u8.CopyTo(tag);
        "Rain"u8.CopyTo(tag.AsSpan(3));
        "Someone"u8.CopyTo(tag.AsSpan(33));

        using var decoder = SoundFile.Open(new MemoryStream([.. file.AsSpan(start), .. tag]));

        Assert.That(decoder.Tags, Is.EqualTo(new SoundTags("Rain", "Someone", null)));
    }

    [Test]
    public void ASoundOfNoTags_SaysNone()
    {
        using var decoder = SoundFile.Open(new MemoryStream(WavFiles.Floats(48000, 1, new float[100])));

        Assert.That(decoder.Tags.IsEmpty, Is.True);
    }

    // Of a bus, what came into it: before its volume, and mixed though muted; silent in the output.
    [Test]
    public void ABussFramesPlayed_AreBeforeItsVolumeAndMute()
    {
        using var engine = new AudioEngine();
        var bus = engine.AddBus(BusId.Master);
        engine.RecordPlayed(bus);
        engine.SetVolume(bus, 0.5f);
        var samples = Enumerable.Repeat(0.4f, 2 * 4800).ToArray();
        engine.Play(engine.AddSound(new SoundData(AudioFormat.Default, samples)), new VoiceSettings { Bus = bus });
        var block = new float[2 * 480];
        engine.Render(block, AudioFormat.Default);
        engine.Render(block, AudioFormat.Default);

        var played = new float[2 * 100];
        Assert.That(engine.CopyPlayed(bus, played), Is.EqualTo(100));
        Assert.That(played, Is.All.EqualTo(0.4f).Within(1e-6f));
        Assert.That(block[^1], Is.EqualTo(0.2f).Within(1e-6f));

        engine.SetMuted(bus, true);
        engine.Render(block, AudioFormat.Default);
        engine.Render(block, AudioFormat.Default);
        engine.CopyPlayed(bus, played);
        Assert.That(played, Is.All.EqualTo(0.4f).Within(1e-6f));
        Assert.That(block, Is.All.Zero);
    }

    [Test]
    public void ABusNotShown_HasNoFrames()
    {
        using var engine = new AudioEngine();
        var bus = engine.AddBus(BusId.Master);
        var removed = engine.AddBus(BusId.Master);
        engine.RecordPlayed(removed);
        engine.RemoveBus(removed);

        Assert.That(engine.CopyPlayed(bus, new float[20]), Is.Zero);
        Assert.That(engine.CopyPlayed(removed, new float[20]), Is.Zero);
    }

    // A silent bus's voice is mixed to be shown, but ranks as silent: it takes no heard voice's place.
    [Test]
    public void AVoiceOfASilentShownBus_TakesNoHeardOnesPlace()
    {
        using var engine = new AudioEngine(new AudioEngineSettings { AudibleVoices = 1 });
        var bus = engine.AddBus(BusId.Master);
        engine.RecordPlayed(bus);
        engine.SetVolume(bus, 0);
        var sound = engine.AddSound(new SoundData(AudioFormat.Default, Enumerable.Repeat(0.4f, 2 * 4800).ToArray()));
        engine.Play(sound, new VoiceSettings { Bus = bus });
        engine.Play(sound, new VoiceSettings { Volume = 0.5f });
        var block = new float[2 * 480];
        engine.Render(block, AudioFormat.Default);
        engine.Render(block, AudioFormat.Default);

        Assert.That(block[^1], Is.EqualTo(0.2f).Within(1e-6f));
    }

    // Whatever the priorities: one heard of a low priority keeps its place over one not heard.
    [Test]
    public void AVoiceOfASilentShownBus_GivesPlaceToOneOfLowerPriority()
    {
        using var engine = new AudioEngine(new AudioEngineSettings { AudibleVoices = 1 });
        var bus = engine.AddBus(BusId.Master);
        engine.RecordPlayed(bus);
        engine.SetVolume(bus, 0);
        var sound = engine.AddSound(new SoundData(AudioFormat.Default, Enumerable.Repeat(0.4f, 2 * 4800).ToArray()));
        engine.Play(sound, new VoiceSettings { Bus = bus });
        engine.Play(sound, new VoiceSettings { Priority = -1 });
        var block = new float[2 * 512];
        engine.Render(block, AudioFormat.Default);
        engine.Render(block, AudioFormat.Default);

        Assert.That(block[^1], Is.EqualTo(0.4f).Within(1e-6f));
        Assert.That(engine.AudibleVoices, Is.EqualTo(1));
    }

    // Of a muted master, the sound of a bus under it is still there to be shown.
    [Test]
    public void AShownBusUnderAMutedMaster_KeepsItsFrames()
    {
        using var engine = new AudioEngine();
        var bus = engine.AddBus(BusId.Master);
        engine.RecordPlayed(bus);
        engine.SetMuted(BusId.Master, true);
        engine.Play(engine.AddSound(new SoundData(AudioFormat.Default, Enumerable.Repeat(0.4f, 2 * 4800).ToArray())),
            new VoiceSettings { Bus = bus });
        var block = new float[2 * 480];
        engine.Render(block, AudioFormat.Default);
        engine.Render(block, AudioFormat.Default);

        var played = new float[2 * 100];
        engine.CopyPlayed(bus, played);
        Assert.That(played, Is.All.EqualTo(0.4f).Within(1e-6f));
        Assert.That(block, Is.All.Zero);
    }

    // A bus's last frames, the newest last, across the end of the ring too.
    [Test]
    public void ThePlayedFrames_AreTheLastMixed()
    {
        using var engine = new AudioEngine();
        var bus = engine.AddBus(BusId.Master);
        engine.RecordPlayed(bus);
        var samples = new float[2 * 6000];
        for (var frame = 0; frame < 6000; frame++)
        {
            samples[2 * frame] = samples[2 * frame + 1] = frame / 6000f;
        }

        engine.Play(engine.AddSound(new SoundData(AudioFormat.Default, samples)), new VoiceSettings { Bus = bus });
        // Whole blocks of the mixer's, so what is stored is what was rendered.
        var block = new float[2 * 1024];
        for (var round = 0; round < 5; round++)
        {
            engine.Render(block, AudioFormat.Default);
        }

        var played = new float[2 * 300];
        Assert.That(engine.CopyPlayed(bus, played), Is.EqualTo(300));
        Assert.That(played[^2], Is.EqualTo(block[^2]));
        Assert.That(played[0], Is.EqualTo(block[2 * (1024 - 300)]));
        // 5120 frames written round 4096: the last of them run across the ring's end.
        var all = new float[2 * AudioEngine.PlayedCapacity];
        engine.CopyPlayed(bus, all);
        Assert.That(all[^2], Is.EqualTo(block[^2]));
        for (var frame = 0; frame < AudioEngine.PlayedCapacity; frame++)
        {
            Assert.That(all[2 * frame], Is.EqualTo((5120 - AudioEngine.PlayedCapacity + frame) / 6000f).Within(1e-6f));
        }
        Assert.That(engine.CopyPlayed(bus, new float[2 * 10000]), Is.EqualTo(AudioEngine.PlayedCapacity));
    }

    [Test]
    public void ThePeaks_AreTheLeastAndGreatestOfEachPart()
    {
        var samples = new float[2 * 1000];
        for (var frame = 0; frame < 1000; frame++)
        {
            samples[2 * frame] = MathF.Sin(frame * .05f);
            samples[2 * frame + 1] = frame / 1000f;
        }

        using var decoder = SoundFile.Open(new MemoryStream(WavFiles.Floats(48000, 2, samples)));
        var peaks = SoundWaveform.Of(decoder, 10);
        while (peaks.ReadOn(decoder, 300))
        {
            Assert.That(peaks.PartsRead, Is.LessThan(10));
        }

        Assert.That(peaks.IsComplete, Is.True);
        for (var bucket = 0; bucket < 10; bucket++)
        {
            var part = Enumerable.Range(bucket * 100, 100);
            Assert.That(peaks.MinimumOf(0, bucket), Is.EqualTo(part.Min(frame => samples[2 * frame])));
            Assert.That(peaks.MaximumOf(0, bucket), Is.EqualTo(part.Max(frame => samples[2 * frame])));
            Assert.That(peaks.MaximumOf(1, bucket), Is.EqualTo((bucket * 100 + 99) / 1000f));
        }
    }

    // A full-scale sine is about 0.707 loud on average, whatever its peaks; a square of half scale, 0.5.
    [Test]
    public void TheLoudnessOfEachPart_IsTheRootOfItsMeanSquare()
    {
        var samples = new float[2 * 4800];
        for (var frame = 0; frame < 4800; frame++)
        {
            samples[2 * frame] = MathF.Sin(frame * 2 * MathF.PI / 48);
            samples[2 * frame + 1] = frame % 2 == 0 ? .5f : -.5f;
        }

        using var decoder = SoundFile.Open(new MemoryStream(WavFiles.Floats(48000, 2, samples)));
        var waveform = SoundWaveform.Of(decoder, 4);
        while (waveform.ReadOn(decoder, 1000))
        {
        }

        for (var part = 0; part < 4; part++)
        {
            Assert.That(waveform.LoudnessOf(0, part), Is.EqualTo(1 / MathF.Sqrt(2)).Within(1e-3));
            Assert.That(waveform.LoudnessOf(1, part), Is.EqualTo(.5f).Within(1e-6));
        }
    }

    // A part not read yet, or of no frames, is silent.
    [Test]
    public void TheLoudnessOfAPartOfNoFrames_IsZero()
    {
        using var decoder = SoundFile.Open(new MemoryStream(WavFiles.Floats(48000, 1, [.5f, .5f])));
        var waveform = SoundWaveform.Of(decoder, 4);
        Assert.That(waveform.LoudnessOf(0, 2), Is.Zero);
        waveform.ReadOn(decoder, 10);

        Assert.That(waveform.LoudnessOf(0, 1), Is.Zero);
        Assert.That(waveform.LoudnessOf(0, 2), Is.EqualTo(.5f));
    }

    // Shorter than it said: the rest of the part cut short is silence, not more of what was read.
    [Test]
    public void ThePartCutShort_IsAsLoudAsItsSilenceMakesIt()
    {
        var samples = Enumerable.Repeat(1f, 1300).ToArray();
        using var decoder = new ShortDecoder(SoundFile.Open(new MemoryStream(WavFiles.Floats(48000, 1, samples))), 4800);
        var waveform = SoundWaveform.Of(decoder, 4);
        while (waveform.ReadOn(decoder, 1000))
        {
        }

        Assert.That(waveform.LoudnessOf(0, 0), Is.EqualTo(1f));
        Assert.That(waveform.LoudnessOf(0, 1), Is.EqualTo(MathF.Sqrt(100f / 1200)).Within(1e-6));
        Assert.That(waveform.LoudnessOf(0, 3), Is.Zero);
    }

    // The least of a part all above zero is above zero too.
    [Test]
    public void ThePeaksOfAPartOfOneSign_AreItsOwn()
    {
        var samples = Enumerable.Range(0, 1000).Select(frame => .5f + frame / 4000f).ToArray();

        using var decoder = SoundFile.Open(new MemoryStream(WavFiles.Floats(48000, 1, samples)));
        var peaks = SoundWaveform.Of(decoder, 10);
        while (peaks.ReadOn(decoder, 1000))
        {
        }

        Assert.That(peaks.MinimumOf(0, 3), Is.EqualTo(samples[300]));
    }

    // Fewer frames than parts: those of none are silence.
    [Test]
    public void ThePeaksOfAPartOfNoFrames_AreZero()
    {
        using var decoder = SoundFile.Open(new MemoryStream(WavFiles.Floats(48000, 1, [.5f, .5f])));
        var peaks = SoundWaveform.Of(decoder, 4);
        peaks.ReadOn(decoder, 10);

        Assert.That(peaks.MinimumOf(0, 1), Is.Zero);
        Assert.That(peaks.MaximumOf(0, 1), Is.Zero);
        Assert.That(peaks.MinimumOf(0, 2), Is.EqualTo(.5f));
    }

    [Test]
    public void ThePeaks_AreReadOfADecoderOfTheirChannelsOnly()
    {
        using var decoder = SoundFile.Open(new MemoryStream(WavFiles.Floats(48000, 1, new float[100])));

        Assert.Throws<ArgumentException>(() => new SoundWaveform(2, 10, 100).ReadOn(decoder, 100));
    }

    // Most tools of Windows write an 8-bit code page there, not UTF-8.
    [Test]
    public void AWavTitleNotOfUtf8_IsReadAsLatin1()
    {
        byte[] info = [.. "INFOINAM"u8, 5, 0, 0, 0, (byte)'C', (byte)'a', (byte)'f', 0xE9, 0, 0];
        byte[] list = [.. "LIST"u8, (byte)info.Length, 0, 0, 0, .. info];

        using var decoder = SoundFile.Open(new MemoryStream([.. WavFiles.Floats(48000, 1, new float[100]), .. list]));

        Assert.That(decoder.Tags.Title, Is.EqualTo("Café"));
    }

    // As of ID3 and WAV: blank is not said.
    [Test]
    public void ABlankComment_SaysNoTitle()
    {
        byte[] comment = [.. "TITLE=  "u8];
        byte[] block = [0, 0, 0, 0, 1, 0, 0, 0, (byte)comment.Length, 0, 0, 0, .. comment];

        Assert.That(Decoding.VorbisComments.Read(block).Tags.IsEmpty, Is.True);
    }

    internal static byte[] Read(string name)
    {
        using var resource = typeof(PlayerSupportTests).Assembly.GetManifestResourceStream("tags." + name);
        using var copy = new MemoryStream();
        resource.CopyTo(copy);
        return copy.ToArray();
    }
}
