using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

/// <summary>Sounds written as Ogg Vorbis and read back by our decoder; the noise they are written of leans to the low
/// end, as sounds do.</summary>
[TestFixture]
public class VorbisWritingTests
{
    [TestCase(44100, 2)]
    [TestCase(48000, 1)]
    [TestCase(22050, 2)]
    [TestCase(8000, 1)]
    public void ATone_DecodesToItsOwnLength_AndClose(int rate, int channels)
    {
        var sound = Tone(new AudioFormat(rate, channels), 2 * rate + 77, 440, 0.5f);

        var decoded = WriteAndRead(sound, 0.6f);

        Assert.That(decoded.Format, Is.EqualTo(sound.Format));
        Assert.That(decoded.Frames, Is.EqualTo(sound.Frames));
        // A tone hides noise beside it some 20 dB under itself, and that much is left there.
        Assert.That(SignalToNoise(sound, decoded), Is.GreaterThan(20));
    }

    // Noise has one lag where it lines up with itself: that lag is 0, at the loudness it had.
    [Test]
    public void Noise_DecodesInTime_AtItsLoudness()
    {
        var sound = Noise(new AudioFormat(48000, 2), 48000, 3);

        var decoded = WriteAndRead(sound, 1).AsSpan();

        var a = sound.AsSpan();
        var best = int.MinValue;
        var bestCorrelation = double.MinValue;
        var gain = 0.0;
        for (var lag = -1200; lag <= 1200; lag++)
        {
            double ab = 0, aa = 0, bb = 0;
            for (var at = 6000; at < 80000; at += 2)
            {
                ab += a[at] * decoded[at + 2 * lag];
                aa += a[at] * a[at];
                bb += decoded[at + 2 * lag] * decoded[at + 2 * lag];
            }

            if (ab / Math.Sqrt(aa * bb) > bestCorrelation)
            {
                bestCorrelation = ab / Math.Sqrt(aa * bb);
                best = lag;
                gain = ab / aa;
            }
        }

        Assert.That(best, Is.Zero);
        Assert.That(bestCorrelation, Is.GreaterThan(0.95));
        Assert.That(gain, Is.EqualTo(1).Within(0.1));
    }

    // The better asked, the more it spends and the closer it is - at the low end noise hides noise little under itself,
    // and the highs of two channels are made one, so their middle is compared; silence costs the least there is.
    [Test]
    public void TheQualityAsked_IsWhatIsSpent()
    {
        var format = new AudioFormat(44100, 2);
        var sound = Noise(format, 5 * 44100, 17);
        var lengths = new List<double>();
        var closeness = new List<double>();
        foreach (var quality in new[] { 0f, 0.5f, 1f })
        {
            var file = new MemoryStream();
            SoundFile.Write(file, sound, SoundEncoding.Vorbis with { Quality = quality });
            lengths.Add(file.ToArray().Length * 8 / 5.0 / 1000);
            var decoded = SoundFile.Read(file.ToArray());
            Assert.That(decoded.Frames, Is.EqualTo(sound.Frames));
            closeness.Add(SignalToNoise(MiddleOf(sound), MiddleOf(decoded)));
        }

        var silent = new MemoryStream();
        SoundFile.Write(silent, new SoundData(format, new float[2 * 5 * 44100]), SoundEncoding.Vorbis);

        TestContext.Out.WriteLine($"kbps at 0, 0.5, 1: {string.Join(", ", lengths.Select(l => l.ToString("F0")))}");
        TestContext.Out.WriteLine($"dB at 0, 0.5, 1: {string.Join(", ", closeness.Select(c => c.ToString("F1")))}");
        Assert.That(lengths, Is.Ordered.Ascending);
        Assert.That(lengths[0], Is.LessThan(lengths[2] * 0.8));
        Assert.That(closeness, Is.Ordered.Ascending);
        Assert.That(closeness[0], Is.GreaterThan(1));
        Assert.That(silent.ToArray().Length * 8 / 5.0 / 1000, Is.LessThan(10));
    }

    // A bitrate asked is what the file has on average, its headers and pages counted.
    [TestCase(44100, 2, 96)]
    [TestCase(48000, 2, 192)]
    [TestCase(22050, 1, 48)]
    public void ABitrateAsked_IsWhatTheFileHas(int rate, int channels, int bitrate)
    {
        var sound = Noise(new AudioFormat(rate, channels), 10 * rate, 23);
        var file = new MemoryStream();

        SoundFile.Write(file, sound, SoundEncoding.Vorbis with { Bitrate = bitrate });

        var written = file.ToArray().Length * 8 / 10.0 / 1000;
        TestContext.Out.WriteLine($"{bitrate} kbps asked, {written:F1} written");
        Assert.That(written, Is.EqualTo(bitrate).Within(5).Percent);
        Assert.That(SoundFile.Read(file.ToArray()).Frames, Is.EqualTo(sound.Frames));
    }

    [Test]
    public void Silence_DecodesToSilence()
    {
        var sound = new SoundData(new AudioFormat(48000, 2), new float[2 * 30000]);

        var decoded = WriteAndRead(sound, 0.6f);

        Assert.That(decoded.Frames, Is.EqualTo(30000));
        Assert.That(decoded.AsSpan().ToArray(), Is.All.EqualTo(0).Within(1e-6));
    }

    // Seconds of silence are packets of a byte, 255 of them filling a page; the page after begins a packet of its own,
    // and the tone after the silence comes whole and in time.
    [Test]
    public void APageFullOfPackets_IsFollowedByAPageOfItsOwn()
    {
        var format = new AudioFormat(48000, 2);
        var silence = 6 * 48000;
        var samples = new float[2 * (silence + 48000)];
        Tone(format, 48000, 440, 0.5f).AsSpan().CopyTo(samples.AsSpan(2 * silence));
        var sound = new SoundData(format, samples);

        var decoded = WriteAndRead(sound, 0.6f);

        Assert.That(decoded.Frames, Is.EqualTo(sound.Frames));
        Assert.That(SignalToNoise(sound, decoded), Is.GreaterThan(15));
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(1024)]
    [TestCase(1025)]
    public void AFewSamples_DecodeToAsFew(int frames)
    {
        var sound = Noise(new AudioFormat(44100, 2), frames, 9);

        Assert.That(WriteAndRead(sound, 0.6f).Frames, Is.EqualTo(frames));
    }

    [Test]
    public void Tags_AreReadAsWritten()
    {
        var tags = new SoundTags("Морской бриз", "Pulsar", "Записи");
        var file = new MemoryStream();
        SoundFile.Write(file, Noise(new AudioFormat(44100, 2), 5000, 3), SoundEncoding.Vorbis with { Tags = tags });

        using var decoder = SoundFile.Open(new MemoryStream(file.ToArray()));

        Assert.That(decoder.Codec, Is.EqualTo("Vorbis"));
        Assert.That(decoder.Tags, Is.EqualTo(tags));
    }

    // Six channels each decode to their own sound: a tone of its own frequency, in the speakers' order.
    [Test]
    public void SixChannels_EachKeepItsOwn()
    {
        var sound = Tone(new AudioFormat(48000, 6), 48000, 300, 0.4f);

        var decoded = WriteAndRead(sound, 0.6f);

        Assert.That(decoded.Format.Channels, Is.EqualTo(6));
        Assert.That(SignalToNoise(sound, decoded), Is.GreaterThan(25));
    }

    // Too loud is cut at the loudest; what is no number is silence; neither breaks the file.
    [Test]
    public void TooLoud_AndNoNumbers_StillDecode()
    {
        var samples = new float[2 * 5000];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = index % 7 == 0 ? float.NaN : index % 2 == 0 ? 5 : -5;
        }

        var decoded = WriteAndRead(new SoundData(new AudioFormat(48000, 2), samples), 0.6f);

        Assert.That(decoded.Frames, Is.EqualTo(5000));
        Assert.That(decoded.AsSpan().ToArray(), Is.All.InRange(-2f, 2f));
    }

    // Ogg never goes back: written where the stream can not, it is the same file.
    [Test]
    public void WrittenForwardOnly_IsTheSameFile()
    {
        var sound = Noise(new AudioFormat(48000, 1), 20000, 11);
        var forward = new ForwardOnlyWrites();
        var file = new MemoryStream();
        SoundFile.Write(forward, sound, SoundEncoding.Vorbis);
        SoundFile.Write(file, sound, SoundEncoding.Vorbis);

        Assert.That(forward.Written, Is.EqualTo(file.ToArray()));
    }

    [Test]
    public void MoreChannelsThanVorbisOrders_AreRefused_AndTheStreamDisposed()
    {
        var file = new MemoryStream();

        Assert.Throws<NotSupportedException>(() =>
            SoundFile.Create(file, new AudioFormat(48000, 9), SoundEncoding.Vorbis));
        Assert.That(file.CanWrite, Is.False);
    }

    private static SoundData WriteAndRead(SoundData sound, float quality)
    {
        var file = new MemoryStream();
        SoundFile.Write(file, sound, SoundEncoding.Vorbis with { Quality = quality });
        return SoundFile.Read(file.ToArray());
    }

    private static SoundData Tone(AudioFormat format, int frames, double frequency, float amplitude)
    {
        var samples = new float[frames * format.Channels];
        for (var frame = 0; frame < frames; frame++)
        {
            for (var channel = 0; channel < format.Channels; channel++)
            {
                samples[frame * format.Channels + channel] =
                    amplitude * (float)Math.Sin(2 * Math.PI * frequency * (channel + 1) * frame / format.SampleRate);
            }
        }

        return new SoundData(format, samples);
    }

    private static SoundData Noise(AudioFormat format, int frames, int seed)
    {
        var random = new Random(seed);
        var samples = new float[frames * format.Channels];
        var previous = new float[format.Channels];
        for (var index = 0; index < samples.Length; index++)
        {
            var channel = index % format.Channels;
            previous[channel] = 0.7f * previous[channel] + 0.3f * (float)(random.NextDouble() * 2 - 1);
            samples[index] = previous[channel];
        }

        return new SoundData(format, samples);
    }

    private static double SignalToNoise(SoundData original, SoundData decoded)
    {
        var a = original.AsSpan();
        var b = decoded.AsSpan();
        var channels = original.Format.Channels;
        var edge = Math.Min(2000 * channels, a.Length / 4);
        double signal = 0;
        double noise = 0;
        for (var index = edge; index < a.Length - edge; index++)
        {
            signal += a[index] * a[index];
            noise += (a[index] - b[index]) * (a[index] - b[index]);
        }

        return 10 * Math.Log10(signal / noise);
    }

    private static SoundData MiddleOf(SoundData sound)
    {
        var samples = sound.AsSpan();
        var channels = sound.Format.Channels;
        var middle = new float[sound.Frames];
        for (var frame = 0; frame < middle.Length; frame++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                middle[frame] += samples[frame * channels + channel] / channels;
            }
        }

        return new SoundData(new AudioFormat(sound.Format.SampleRate, 1), middle);
    }
}
