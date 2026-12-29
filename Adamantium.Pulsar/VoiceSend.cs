namespace Adamantium.Pulsar;

/// <summary>A bus a voice goes to beside its own, and how loud: 0 for none. Its sound goes there by the voice's volume, not turned down by its distance, its cone or its pan.</summary>
public readonly record struct VoiceSend(BusId Bus, float Volume);
