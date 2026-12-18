using NUnit.Framework;

namespace Adamantium.Pulsar.Tests;

// A bus recorded to a file as it plays: what is heard of it, after its volume, written on a thread of its own.
public partial class AudioEngineTests
{
    private const float Quantum = 1f / 32768;

    [Test]
    public void TheMasterRecorded_IsWhatIsHeard_FrameForFrame()
    {
        var file = new MemoryStream();
        _engine.Play(Add(Noise(3000)));
        var recording = _engine.Record(BusId.Master, file, SoundEncoding.Wav);

        var heard = Render(4096);
        recording.Stop();

        var written = SoundFile.Read(file.ToArray());
        Assert.Multiple(() =>
        {
            Assert.That(recording.Problem, Is.Null);
            Assert.That(recording.Frames, Is.EqualTo(4096));
            Assert.That(written.Format, Is.EqualTo(AudioFormat.Default));
            Assert.That(written.AsSpan().ToArray(), Is.EqualTo(heard).Within(Quantum));
        });
    }

    // Turned down, it is recorded turned down; the master's own volume does not come into it.
    [Test]
    public void ABusRecorded_IsAfterItsVolume()
    {
        var file = new MemoryStream();
        var bus = _engine.AddBus(BusId.Master);
        _engine.SetVolume(bus, 0.5f);
        _engine.SetVolume(BusId.Master, 0.25f);
        _engine.Play(Add(Constant(4000)), new VoiceSettings { Bus = bus });
        using var recording = _engine.Record(bus, file, SoundEncoding.Wav);

        Render(2048);
        recording.Stop();

        Assert.That(Last(SoundFile.Read(file.ToArray()).AsSpan().ToArray()), Is.EqualTo(Middle * 0.5f).Within(Quantum));
    }

    // Until it is stopped, a file asked for meanwhile left untouched; then again, into another file.
    [Test]
    public void ABus_IsRecordedOnceAtATime()
    {
        var recording = _engine.Record(BusId.Master, new MemoryStream(), SoundEncoding.Wav);

        var refused = new MemoryStream();
        Assert.Throws<InvalidOperationException>(() => _engine.Record(BusId.Master, refused, SoundEncoding.Wav));
        Assert.That(refused.CanWrite, Is.True);
        Assert.That(refused.Length, Is.Zero);
        recording.Stop();
        Assert.DoesNotThrow(() => _engine.Record(BusId.Master, new MemoryStream(), SoundEncoding.Wav).Stop());
    }

    [Test]
    public void ARecordingOfNoBus_LeavesItsStream_OfACodecNotWritten_DisposesIt()
    {
        var engine = new AudioEngine();
        var bus = engine.AddBus(BusId.Master);
        engine.RemoveBus(bus);
        var first = new MemoryStream();
        var second = new MemoryStream();

        Assert.Throws<ArgumentException>(() => engine.Record(bus, first, SoundEncoding.Wav));
        Assert.Throws<NotSupportedException>(() => engine.Record(BusId.Master, second, new SoundEncoding("AAC")));
        Assert.That(first.CanWrite, Is.True);
        Assert.That(first.Length, Is.Zero);
        Assert.That(second.CanWrite, Is.False);
    }

    // The engine disposed, what it played is written and the file finished.
    [Test]
    public void TheEngineDisposed_FinishesItsRecordings()
    {
        var file = new MemoryStream();
        _engine.Play(Add(Constant(4000)));
        var recording = _engine.Record(BusId.Master, file, SoundEncoding.Wav);
        Render(1024);

        _engine.Dispose();

        Assert.That(SoundFile.Read(file.ToArray()).Frames, Is.EqualTo(1024));
        Assert.That(recording.Problem, Is.Null);
    }

    // A file that can not be written: the recording says why, and the sound goes on.
    [Test]
    public void AFileThatFails_IsTold_AndTheSoundGoesOn()
    {
        var recording = _engine.Record(BusId.Master, new FailingWrites(), SoundEncoding.Wav);
        _engine.Play(Add(Constant(4000)));

        var heard = Render(2048);
        recording.Stop();

        Assert.That(recording.Problem, Does.Contain("full"));
        Assert.That(Last(heard), Is.EqualTo(Middle).Within(Exact));
    }

    // A file that keeps the recording waiting more than two seconds: what did not fit is left out, and told of.
    [Test]
    public void ARecordingFallingBehind_LeavesOutWhatDoesNotFit_AndTellsOfIt()
    {
        var file = new HeldWrites();
        var recording = _engine.Record(BusId.Master, file, SoundEncoding.Wav);

        Render(3 * Rate);
        file.Let();
        recording.Stop();

        Assert.That(recording.Problem, Does.Contain("left out"));
        Assert.That(recording.Frames, Is.LessThan(3 * Rate));
    }

    // Stopped from two threads at once, neither call returns before the file is finished.
    [Test]
    public void StoppedTwiceAtOnce_BothWaitForTheFile()
    {
        var file = new HeldWrites();
        var recording = _engine.Record(BusId.Master, file, SoundEncoding.Wav);
        Render(1024);

        using var entered = new CountdownEvent(2);
        Task[] stops = [Task.Run(() => StopEntered(recording, entered)), Task.Run(() => StopEntered(recording, entered))];
        Assert.That(entered.Wait(5000), Is.True);

        Assert.That(Task.WaitAny(stops, 200), Is.EqualTo(-1));
        file.Let();
        Assert.That(Task.WaitAll(stops, 5000), Is.True);
        Assert.That(file.CanWrite, Is.False);
    }

    // A disposed engine records nothing, and the file asked for is left untouched.
    [Test]
    public void ADisposedEngine_RefusesARecording_AndLeavesItsStream()
    {
        var engine = new AudioEngine();
        engine.Dispose();
        var file = new MemoryStream();

        Assert.Throws<ObjectDisposedException>(() => engine.Record(BusId.Master, file, SoundEncoding.Wav));
        Assert.That(file.CanWrite, Is.True);
        Assert.That(file.Length, Is.Zero);
    }

    // While a file is begun the engine goes on, and the bus is held: another recording of it is refused.
    [Test]
    public void WhileAFileIsBegun_TheBusIsHeld()
    {
        var file = new HeldBeginning();
        var first = Task.Run(() => _engine.Record(BusId.Master, file, SoundEncoding.Wav));
        Assert.That(file.WaitBegun(TimeSpan.FromSeconds(5)), Is.True);
        var other = new MemoryStream();

        Assert.Throws<InvalidOperationException>(() => _engine.Record(BusId.Master, other, SoundEncoding.Wav));
        Assert.That(other.CanWrite, Is.True);
        file.Let();
        Assert.That(first.Wait(5000), Is.True);
        first.Result.Stop();
    }

    // The engine disposed while a file is begun: no recording comes of it, and the stream begun is disposed.
    [Test]
    public void TheEngineDisposedWhileAFileIsBegun_RefusesIt_AndDisposesItsStream()
    {
        var engine = new AudioEngine();
        var file = new HeldBeginning();
        var record = Task.Run(() => engine.Record(BusId.Master, file, SoundEncoding.Wav));
        Assert.That(file.WaitBegun(TimeSpan.FromSeconds(5)), Is.True);

        engine.Dispose();
        file.Let();

        var thrown = Assert.Throws<AggregateException>(() => record.Wait(5000));
        Assert.That(thrown.InnerException, Is.TypeOf<ObjectDisposedException>());
        Assert.That(file.CanWrite, Is.False);
    }

    private static void StopEntered(AudioRecording recording, CountdownEvent entered)
    {
        entered.Signal();
        recording.Stop();
    }
}
