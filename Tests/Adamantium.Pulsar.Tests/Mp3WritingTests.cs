using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

/// <summary>Sounds written as MP3 and read back by our decoder; the noise they are written of leans to the low end, as
/// sounds do.</summary>
[TestFixture]
public class Mp3WritingTests
{
    [TestCase(44100, 2, 128)]
    [TestCase(48000, 2, 192)]
    [TestCase(32000, 1, 64)]
    [TestCase(24000, 2, 64)]
    [TestCase(22050, 1, 48)]
    [TestCase(16000, 2, 48)]
    [TestCase(11025, 1, 32)]
    [TestCase(8000, 1, 24)]
    public void ATone_DecodesToItsOwnLength_AndClose(int rate, int channels, int bitrate)
    {
        var sound = Tone(new AudioFormat(rate, channels), 2 * rate, 1000, 0.5f);

        var decoded = WriteAndRead(sound, bitrate);

        Assert.That(decoded.Format, Is.EqualTo(sound.Format));
        Assert.That(decoded.Frames, Is.EqualTo(sound.Frames));
        Assert.That(SignalToNoise(sound, decoded), Is.GreaterThan(40));
    }

    // Noise has one lag where it lines up with itself: that lag is 0, at the loudness it had.
    [Test]
    public void Noise_DecodesInTime_AtItsLoudness()
    {
        var sound = Noise(new AudioFormat(48000, 1), 48000, 3);

        var decoded = WriteAndRead(sound, 320);

        var a = sound.AsSpan();
        var b = decoded.AsSpan();
        var best = int.MinValue;
        var bestCorrelation = double.MinValue;
        var gain = 0.0;
        for (var lag = -1200; lag <= 1200; lag++)
        {
            double ab = 0, aa = 0, bb = 0;
            for (var at = 3000; at < 40000; at += 2)
            {
                ab += a[at] * b[at + lag];
                aa += a[at] * a[at];
                bb += b[at + lag] * b[at + lag];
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

    // A sharp start is coded in short blocks: what is heard before it, which was silence, stays far below it.
    [TestCase(128)]
    [TestCase(320)]
    public void ASharpStart_HasLittleHeardBeforeIt(int bitrate)
    {
        var format = new AudioFormat(44100, 2);
        var noise = Noise(format, 44100, 13).AsSpan();
        var samples = new float[noise.Length];
        const int start = 20000;
        for (var index = 2 * start; index < 2 * (start + 4000); index++)
        {
            samples[index] = noise[index];
        }

        var decoded = WriteAndRead(new SoundData(format, samples), bitrate).AsSpan();

        double before = 0, burst = 0;
        for (var index = 2 * (start - 600); index < 2 * (start - 30); index++)
        {
            before += decoded[index] * decoded[index];
        }

        for (var index = 2 * start; index < 2 * (start + 570); index++)
        {
            burst += decoded[index] * decoded[index];
        }

        var heard = 10 * Math.Log10(before / burst);
        TestContext.Out.WriteLine($"{bitrate} kbps: before the start {heard:F1} dB");
        Assert.That(heard, Is.LessThan(-30));
    }

    // The nearest bitrate the format has: 130 is 128; the file is as long as the bitrate makes it.
    [TestCase(44100, 2, 130, 128)]
    [TestCase(48000, 1, 90, 96)]
    [TestCase(32000, 2, 1000, 320)]
    [TestCase(22050, 2, 100, 96)]
    [TestCase(8000, 1, 1000, 160)]
    public void TheBitrate_IsTheNearestTheFormatHas(int rate, int channels, int asked, int written)
    {
        var sound = Noise(new AudioFormat(rate, channels), 10 * rate, 5);

        var file = new MemoryStream();
        SoundFile.Write(file, sound, SoundEncoding.Mp3 with { Bitrate = asked });

        // The file also holds the filter banks' delay, its own and the decoder's.
        var seconds = (sound.Frames + 1104 + 529.0) / rate;
        Assert.That(file.ToArray().Length * 8 / seconds / 1000, Is.EqualTo(written).Within(written * 0.02));
    }

    // Without a bitrate it follows the sound: the better asked, the more it spends; silence costs the least there is.
    [Test]
    public void WithoutABitrate_TheQualityAskedIsWhatIsSpent()
    {
        var format = new AudioFormat(44100, 2);
        var sound = Noise(format, 5 * 44100, 17);
        var lengths = new List<double>();
        foreach (var quality in new[] { 0f, 0.5f, 1f })
        {
            var file = new MemoryStream();
            SoundFile.Write(file, sound, SoundEncoding.Mp3 with { Quality = quality });
            lengths.Add(file.ToArray().Length * 8 / 5.0 / 1000);
            var decoded = SoundFile.Read(file.ToArray());
            Assert.That(decoded.Frames, Is.EqualTo(sound.Frames));
            Assert.That(SignalToNoise(sound, decoded), Is.GreaterThan(5));
        }

        var silent = new MemoryStream();
        SoundFile.Write(silent, new SoundData(format, new float[2 * 5 * 44100]), SoundEncoding.Mp3);

        Assert.That(lengths, Is.Ordered.Ascending);
        Assert.That(lengths[0], Is.LessThan(lengths[2] * 0.8));
        Assert.That(silent.ToArray().Length * 8 / 5.0 / 1000, Is.LessThan(40));
        Assert.That(silent.ToArray().AsSpan(0, 200).IndexOf("Xing"u8), Is.GreaterThan(0));
    }

    [Test]
    public void Tags_AreReadAsWritten()
    {
        var tags = new SoundTags("Морской бриз", "Pulsar", "Записи");
        var file = new MemoryStream();
        SoundFile.Write(file, Noise(new AudioFormat(44100, 2), 5000, 3), SoundEncoding.Mp3 with { Tags = tags });

        using var decoder = SoundFile.Open(new MemoryStream(file.ToArray()));

        Assert.That(decoder.Tags, Is.EqualTo(tags));
        Assert.That(SoundFile.Read(file.ToArray()).Frames, Is.EqualTo(5000));
    }

    [Test]
    public void Silence_DecodesToSilence()
    {
        var sound = new SoundData(new AudioFormat(48000, 2), new float[2 * 30000]);

        var decoded = WriteAndRead(sound, 128);

        Assert.That(decoded.Frames, Is.EqualTo(30000));
        Assert.That(decoded.AsSpan().ToArray(), Is.All.EqualTo(0).Within(1e-6));
    }

    [TestCase(1)]
    [TestCase(10)]
    [TestCase(1152)]
    public void AFewSamples_DecodeToAsFew(int frames)
    {
        var sound = Noise(new AudioFormat(44100, 2), frames, 9);

        Assert.That(WriteAndRead(sound, 128).Frames, Is.EqualTo(frames));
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

        var decoded = WriteAndRead(new SoundData(new AudioFormat(48000, 2), samples), 128);

        Assert.That(decoded.Frames, Is.EqualTo(5000));
        Assert.That(decoded.AsSpan().ToArray(), Is.All.InRange(-1.5f, 1.5f));
    }

    // Written where it can not go back, it says neither its frames nor its end: it is read whole, from its start.
    [Test]
    public void WrittenForwardOnly_IsReadFromItsStart()
    {
        var sound = Noise(new AudioFormat(48000, 1), 20000, 11);
        var file = new ForwardOnlyWrites();
        SoundFile.Write(file, sound, SoundEncoding.Mp3 with { Bitrate = 320 });

        var decoded = SoundFile.Read(file.Written);

        Assert.That(decoded.Frames, Is.InRange(20000, 20000 + 2 * 1152));
        var trimmed = new SoundData(sound.Format, decoded.AsSpan()[..20000].ToArray());
        Assert.That(SignalToNoise(sound, trimmed), Is.GreaterThan(10));
    }

    [TestCase(96000, 2)]
    [TestCase(48000, 6)]
    public void AFormatMp3DoesNotHold_IsRefused_AndTheStreamDisposed(int rate, int channels)
    {
        var file = new MemoryStream();

        Assert.Throws<NotSupportedException>(() => SoundFile.Create(file, new AudioFormat(rate, channels), SoundEncoding.Mp3));
        Assert.That(file.CanWrite, Is.False);
    }

    private static SoundData WriteAndRead(SoundData sound, int bitrate)
    {
        var file = new MemoryStream();
        SoundFile.Write(file, sound, SoundEncoding.Mp3 with { Bitrate = bitrate });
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
}
