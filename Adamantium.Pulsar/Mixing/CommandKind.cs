namespace Adamantium.Pulsar.Mixing;

internal enum CommandKind
{
    Play,
    Stop,
    SetVoicePaused,
    SetVoiceVolume,
    SetVoicePitch,
    SetVoiceSpeed,
    SetVoicePan,
    SetVoicePlace,
    SetListener,
    AddBus,
    RemoveBus,
    SetBusVolume,
    SetBusMuted,
    SetBusSolo,
    SetBusPaused,
    KeepBusPlayed,
    SetBusProcessor,
    SetSpatializer,
}
