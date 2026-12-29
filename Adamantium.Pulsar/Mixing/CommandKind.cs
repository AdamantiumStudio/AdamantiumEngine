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
    SetVoiceSends,
    SetListener,
    AddBus,
    RemoveBus,
    SetBusVolume,
    SetBusMuted,
    SetBusSolo,
    SetBusPaused,
    KeepBusPlayed,
    RecordBus,
    SetBusProcessor,
    SetSpatializer,
}
