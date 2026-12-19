using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

// A recording of a sound of its own - a graph's node's -, written to by whatever plays it.
public class AudioRecordingTests
{
    private const float Quantum = 1f / 32768;

    [Test]
    public void ARecordingOfItsOwn_IsWhatItWasGiven_UntilStopped()
    {
        var file = new MemoryStream();
        var recording = new AudioRecording(file, SoundEncoding.Wav);
        var given = new float[2 * 1000];
        for (var i = 0; i < given.Length; i++) given[i] = MathF.Sin(i * 0.01f) * 0.5f;

        recording.Write(given.AsSpan(0, 1200));
        recording.Write(given.AsSpan(1200));
        recording.Stop();
        recording.Write(given);

        var written = SoundFile.Read(file.ToArray());
        Assert.Multiple(() =>
        {
            Assert.That(recording.Problem, Is.Null);
            Assert.That(recording.Frames, Is.EqualTo(1000));
            Assert.That(written.Format, Is.EqualTo(AudioFormat.Default));
            Assert.That(written.AsSpan().ToArray(), Is.EqualTo(given).Within(Quantum));
        });
    }

    [Test]
    public void ABusRecording_IsWrittenByItsEngineAlone()
    {
        using var engine = new AudioEngine();
        var recording = engine.Record(BusId.Master, new MemoryStream(), SoundEncoding.Wav);
        using var own = new AudioRecording(new MemoryStream(), SoundEncoding.Wav);

        Assert.Multiple(() =>
        {
            Assert.That(recording.RecordsBus, Is.True);
            Assert.That(own.RecordsBus, Is.False);
            Assert.Throws<InvalidOperationException>(() => recording.Write(new float[2]));
        });
        recording.Stop();
    }

    [Test]
    public void ARecordingOfACodecNotWritten_DisposesItsStream()
    {
        var file = new MemoryStream();

        Assert.Throws<NotSupportedException>(() => _ = new AudioRecording(file, new SoundEncoding("AAC")));
        Assert.That(file.CanWrite, Is.False);
    }
}
