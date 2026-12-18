### Added

- Pulsar writes sound files: `ISoundEncoder`, made by `SoundFile.Create(stream, format, encoding)`, codes blocks of
  samples as they come; `SoundFile.Write(stream, sound, encoding)` writes a whole sound. `SoundEncoding` names the codec
  and the tags. WAV is written as 16-bit samples, the format extensible for more than two channels or speakers other
  than the usual, the title, artist and album in LIST INFO; where the stream can not seek, its lengths say "as long as
  the file".
- `AudioEngine.Record(bus, stream, encoding)` records what is heard of a bus, after its volume, 48 kHz stereo, until
  `AudioRecording.Stop`: the output's thread only copies each block into a ring of two seconds, a thread of the
  recording codes it. A file that fails or falls behind is told by `AudioRecording.Problem`, and the sound goes on;
  disposing the engine finishes its recordings.
