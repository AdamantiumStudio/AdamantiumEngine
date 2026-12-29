namespace Adamantium.Pulsar;

/// <summary>The buses a voice goes to beside its own - the reverberation of the room it is in -: two, so that it passes from one to another evenly.</summary>
public readonly record struct VoiceSends(VoiceSend First, VoiceSend Second = default);
