using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

/// <summary>Sounds written to files and read back.</summary>
[TestFixture]
public class SoundFileWritingTests
{
    private const float Quantum = 1f / 32768;

    [Test]
    public void AWavWritten_IsReadBackSampleForSample_WithItsTags()
    {
        var random = new Random(7);
        var samples = new float[2 * 5000];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = random.Next(-32768, 32768) * Quantum;
        }

        var file = new MemoryStream();
        var tags = new SoundTags("Night Drive", "Adamantium", "Tests");
        SoundFile.Write(file, new SoundData(new AudioFormat(44100, 2), samples), SoundEncoding.Wav with { Tags = tags });

        using var decoder = SoundFile.Open(new MemoryStream(file.ToArray()));
        var read = new float[samples.Length];
        Assert.Multiple(() =>
        {
            Assert.That(decoder.Format, Is.EqualTo(new AudioFormat(44100, 2)));
            Assert.That(decoder.Frames, Is.EqualTo(5000));
            Assert.That(decoder.Codec, Is.EqualTo("WAV"));
            Assert.That(decoder.Tags, Is.EqualTo(tags));
            Assert.That(decoder.Read(read), Is.EqualTo(5000));
            Assert.That(read, Is.EqualTo(samples));
        });
    }

    // Too loud is cut at the loudest a sample holds; what is no number is silence.
    [Test]
    public void TooLoud_IsCut_AndNoNumberIsSilence()
    {
        var file = new MemoryStream();
        SoundFile.Write(file, new SoundData(new AudioFormat(48000, 1), [1.5f, -2f, float.NaN, 0.25f]), SoundEncoding.Wav);

        Assert.That(SoundFile.Read(file.ToArray()).AsSpan().ToArray(), Is.EqualTo(new[] { 1 - Quantum, -1f, 0f, 0.25f }));
    }

    // Six channels, or speakers other than the usual: the extensible format, with the speakers it names.
    [TestCase(6, Speakers.None)]
    [TestCase(2, Speakers.FrontLeft | Speakers.LowFrequency)]
    public void SpeakersNotTheUsual_AreWrittenAsTheyAre(int channels, Speakers speakers)
    {
        var format = new AudioFormat(48000, channels, speakers);
        var file = new MemoryStream();

        SoundFile.Write(file, new SoundData(format, new float[channels * 10]), SoundEncoding.Wav);

        var bytes = file.ToArray();
        Assert.That(BitConverter.ToUInt16(bytes, 20), Is.EqualTo(0xFFFE));
        Assert.That(SoundFile.Read(bytes).Format, Is.EqualTo(format));
    }

    [Test]
    public void TheUsualSpeakers_AreThePlainFormat()
    {
        var file = new MemoryStream();

        SoundFile.Write(file, new SoundData(new AudioFormat(48000, 2), new float[20]), SoundEncoding.Wav);

        Assert.That(BitConverter.ToUInt16(file.ToArray(), 20), Is.EqualTo(1));
    }

    // Written where it can not go back, its lengths say "as long as the file", and it is read to its end.
    [Test]
    public void AWavWrittenForwardOnly_IsReadToItsEnd()
    {
        var file = new ForwardOnlyWrites();
        using (var encoder = SoundFile.Create(file, new AudioFormat(48000, 1), SoundEncoding.Wav))
        {
            encoder.Write([0.5f, -0.5f, 0.25f]);
            encoder.Finish();
        }

        Assert.That(SoundFile.Read(file.Written).AsSpan().ToArray(), Is.EqualTo(new[] { 0.5f, -0.5f, 0.25f }));
    }

    [TestCase("WAV")]
    [TestCase("MP3")]
    [TestCase("Vorbis")]
    public void AnEncoder_TakesWholeFrames_AndNothingOnceFinished(string codec)
    {
        using var encoder = SoundFile.Create(new MemoryStream(), new AudioFormat(48000, 2), new SoundEncoding(codec));

        Assert.Throws<ArgumentException>(() => encoder.Write([0.5f]));
        encoder.Write([0.5f, 0.5f]);
        encoder.Finish();
        Assert.Throws<InvalidOperationException>(() => encoder.Write([0.5f, 0.5f]));
        Assert.That(encoder.Frames, Is.EqualTo(1));
    }

    [Test]
    public void ACodecNotWritten_IsRefused_AndTheStreamDisposed()
    {
        var file = new MemoryStream();

        Assert.Throws<NotSupportedException>(() => SoundFile.Create(file, AudioFormat.Default, new SoundEncoding("AAC")));
        Assert.That(file.CanWrite, Is.False);
    }

    // Tags of empty strings say nothing, and no tag is written of them.
    [TestCase("WAV", "LIST")]
    [TestCase("MP3", "ID3")]
    public void EmptyTags_AreNotWritten(string codec, string tag)
    {
        var file = new MemoryStream();
        var sound = new SoundData(new AudioFormat(44100, 2), new float[2 * 4410]);

        SoundFile.Write(file, sound, new SoundEncoding(codec) { Tags = new SoundTags("", "", null) });

        Assert.That(file.ToArray().AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(tag)), Is.EqualTo(-1));
        Assert.That(SoundFile.Read(file.ToArray()).Frames, Is.EqualTo(sound.Frames));
    }

    // A stream that can not be written, or a format of no channels, is refused before anything, and the stream disposed.
    [Test]
    public void AStreamNotWritable_OrNoChannels_IsRefused_AndTheStreamDisposed()
    {
        var readOnly = new MemoryStream(new byte[16], writable: false);
        var noChannels = new MemoryStream();

        Assert.Throws<ArgumentException>(() => SoundFile.Create(readOnly, AudioFormat.Default, SoundEncoding.Vorbis));
        Assert.Throws<ArgumentException>(() => SoundFile.Create(noChannels, new AudioFormat(48000, 0), SoundEncoding.Mp3));
        Assert.That(readOnly.CanRead, Is.False);
        Assert.That(noChannels.CanWrite, Is.False);
    }

    [Test]
    public void NoSound_IsRefused_AndTheStreamDisposed()
    {
        var file = new MemoryStream();

        Assert.Throws<ArgumentNullException>(() => SoundFile.Write(file, null, SoundEncoding.Wav));
        Assert.That(file.CanWrite, Is.False);
    }
}
