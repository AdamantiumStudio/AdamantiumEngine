using Adamantium.Pulsar.Mixing;

namespace Adamantium.Pulsar;

public sealed partial class AudioEngine
{
    private readonly List<AudioRecording> _recordings = [];

    /// <summary>Records what is heard of the bus, after its volume, to the stream as a file of the encoding, 48 kHz stereo, until stopped.</summary>
    /// <exception cref="ArgumentException">The engine has no such bus.</exception>
    /// <exception cref="InvalidOperationException">The bus is being recorded already.</exception>
    /// <exception cref="NotSupportedException">The encoding's codec is not one written.</exception>
    public AudioRecording Record(BusId bus, Stream stream, SoundEncoding encoding)
    {
        var encoder = SoundFile.Create(stream, AudioFormat.Default, encoding);
        try
        {
            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                var slot = SlotOf(bus);
                if (_recordings.Exists(other => other.Bus == bus))
                {
                    throw new InvalidOperationException("The bus is being recorded already.");
                }

                var recording = new AudioRecording(this, bus, encoder);
                _recordings.Add(recording);
                Post(new Command { Kind = CommandKind.RecordBus, Slot = slot, Recorded = recording.Recorded });
                recording.Start();
                return recording;
            }
        }
        catch
        {
            encoder.Dispose();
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
