### Added

- Pulsar writes sound files: `ISoundEncoder`, made by `SoundFile.Create(stream, format, encoding)`, codes blocks of
  samples as they come; `SoundFile.Write(stream, sound, encoding)` writes a whole sound. `SoundEncoding` names the codec
  and the tags. WAV is written as 16-bit samples, the format extensible for more than two channels or speakers other
  than the usual, the title, artist and album in LIST INFO; where the stream can not seek, its lengths say "as long as
  the file".
- MP3 is written too: `SoundEncoding.Mp3`, MPEG-1 Layer III of one channel or two at 32, 44.1 or 48 kHz. Its bitrate
  follows the sound, spending what `SoundEncoding.Quality` (0 to 1, 0.6 when not said) asks; `SoundEncoding.Bitrate`
  in kilobits a second holds it constant at the nearest the format has. Sharp starts are coded in short blocks, so
  little is heard before them; two channels are coded as the middle and the side where that costs less. The first
  frame tells the frames, where each hundredth begins, and how much of the start and end to drop, so the file decodes
  to the sound's own length; where the stream can not seek, only the start is told.
- `AudioEngine.Record(bus, stream, encoding)` records what is heard of a bus, after its volume, 48 kHz stereo, until
  `AudioRecording.Stop`: the output's thread only copies each block into a ring of two seconds, a thread of the
  recording codes it. A file that fails or falls behind is told by `AudioRecording.Problem`, and the sound goes on;
  disposing the engine finishes its recordings.
