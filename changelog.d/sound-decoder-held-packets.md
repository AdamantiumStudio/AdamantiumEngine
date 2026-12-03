### Added

- `ISoundPacketDecoder.PacketsHeld` says how many packets late a decoder gives a packet's frames, and
  `ISoundPacketDecoder.Finish` gives those still held once the packets are over; by default none are held.
