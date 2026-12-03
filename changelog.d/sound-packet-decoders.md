### Added

- `ISoundPacketDecoder` decodes a sound's packets one by one, as a container other than a sound file hands them over:
  `OpusPacketDecoder` from Opus's identification header, `VorbisPacketDecoder` from Vorbis's three headers. The Ogg
  decoders read their packets through them.
