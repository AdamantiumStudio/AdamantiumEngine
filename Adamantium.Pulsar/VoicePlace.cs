namespace Adamantium.Pulsar;

/// <summary>Where a voice is in space, from its <see cref="Listener"/>, and how it moves. In meters, in the world's axes:
/// its position less the listener's, taken in double and then made float, so that what is near is not lost far from the
/// world's origin. Its occlusion is how much of its way to the listener is closed, 0 open to 1 closed: what an engine's
/// <see cref="ISpatializer"/> hears it by; a voice panned is heard as if nothing were in the way.</summary>
public readonly record struct VoicePlace
{
    public Vector3F Position { get; init; }

    public float Occlusion { get; init; }

    /// <summary>In meters a second: what the Doppler shift goes by, with the listener's.</summary>
    public Vector3F Velocity { get; init; }

    /// <summary>Which way it sounds, of any length, for its <see cref="SoundCone"/>; none for every way alike.</summary>
    public Vector3F Facing { get; init; }
}
