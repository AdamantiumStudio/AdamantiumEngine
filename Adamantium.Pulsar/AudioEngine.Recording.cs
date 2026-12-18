using Adamantium.Pulsar.Mixing;

namespace Adamantium.Pulsar;

public sealed partial class AudioEngine
{
    private readonly List<AudioRecording> _recordings = [];
    private readonly List<BusId> _beginning = [];

    /// <summary>Records what is heard of the bus, after its volume, to the stream as a file of the encoding, 48 kHz stereo,
    /// until stopped. Refused for the engine or the bus, the stream is left as it was; refused for the stream or the
    /// encoding, or failing once the file is begun, it is disposed - <see cref="SoundFile.Create"/> owns it from there.
    /// The bus is held while the file is begun, outside the engine's lock.</summary>
    /// <exception cref="ArgumentException">The engine has no such bus (<c>bus</c>), the stream left as it was - or
    /// disposed, where the bus went while the file was begun; or the stream can not be written (<c>stream</c>), and is
    /// disposed.</exception>
    /// <exception cref="InvalidOperationException">The bus is being recorded already; the stream is left as it was.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The engine is disposed; the stream is left as it was - or disposed,
    /// where the engine went while the file was begun.</exception>
    /// <exception cref="NotSupportedException">The encoding's codec is not one written; the stream is disposed.</exception>
    public AudioRecording Record(BusId bus, Stream stream, SoundEncoding encoding)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(encoding);
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            SlotOf(bus);
            if (_beginning.Contains(bus) || _recordings.Exists(other => other.Bus == bus))
            {
                throw new InvalidOperationException("The bus is being recorded already.");
            }

            _beginning.Add(bus);
        }

        ISoundEncoder encoder;
        try
        {
            encoder = SoundFile.Create(stream, AudioFormat.Default, encoding);
        }
        catch
        {
            lock (_lock)
            {
                _beginning.Remove(bus);
            }

            throw;
        }

        AudioRecording recording = null;
        try
        {
            lock (_lock)
            {
                _beginning.Remove(bus);
                ObjectDisposedException.ThrowIf(_disposed, this);
                var slot = SlotOf(bus);
                recording = new AudioRecording(this, bus, encoder);
                _recordings.Add(recording);
                Post(new Command { Kind = CommandKind.RecordBus, Slot = slot, Recorded = recording.Recorded });
                recording.Start();
                return recording;
            }
        }
        catch
        {
            // Out of the lock: the stream's disposal is the caller's I/O.
            try
            {
                if (recording != null)
                {
                    EndRecording(recording);
                }
            }
            finally
            {
                encoder.Dispose();
            }

            throw;
        }
    }

    internal void EndRecording(AudioRecording recording)
    {
        lock (_lock)
        {
            var bus = recording.Bus;
            if (_recordings.Remove(recording) && !_disposed && (bus == BusId.Master || _buses.Holds(bus.Slot, bus.Generation)))
            {
                Post(new Command { Kind = CommandKind.RecordBus, Slot = bus.Slot });
            }
        }
    }

    private void StopRecordings()
    {
        AudioRecording[] recordings;
        lock (_lock)
        {
            recordings = [.. _recordings];
        }

        foreach (var recording in recordings)
        {
            recording.Stop();
        }
    }
}
