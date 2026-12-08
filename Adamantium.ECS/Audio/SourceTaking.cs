using Adamantium.ECS.Components;

namespace Adamantium.ECS.Audio;

/// <summary>What of an <see cref="AudioSource"/> is taken as its voice begins: a change of any of it plays it again.
/// </summary>
internal readonly record struct SourceTaking(string SoundPath, bool Loops, bool IsSpatial, float Near, float Far,
    bool PlaysWhilePaused)
{
    public static SourceTaking Of(AudioSource source) => new(source.SoundPath, source.Loops, source.IsSpatial,
        source.NearDistance, source.FarDistance, source.PlaysWhilePaused);
}
