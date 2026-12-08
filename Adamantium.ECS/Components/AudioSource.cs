using Adamantium.MVVM;

namespace Adamantium.ECS.Components;

/// <summary>A sound its entity plays while a game plays, heard from where the entity is: played by the game's audio
/// service (<see cref="Audio.IAudioService"/>), at the start of the game or when the game's code asks.</summary>
[ViewModel]
[InspectorComponent(ComponentGroups.Audio, Icon = "AudioSourceIcon")]
public partial class AudioSource : Component
{
    public AudioSource()
    {
        Volume = 1f;
        Pitch = 1f;
        PlaysOnStart = true;
        IsSpatial = true;
        NearDistance = 1f;
        FarDistance = 1000f;
    }

    /// <summary>The sound asset it plays; null or empty for none.</summary>
    [Bindable]
    public partial string SoundPath { get; set; }

    /// <summary>How loud it plays: 1 as the sound is, 0 silent.</summary>
    [Bindable]
    public partial float Volume { get; set; }

    /// <summary>How high it plays, its speed with it: 1 as the sound is, 2 an octave up.</summary>
    [Bindable]
    public partial float Pitch { get; set; }

    /// <summary>Whether it plays over again from its end - as the sound's loop says, or the whole of it.</summary>
    [Bindable]
    public partial bool Loops { get; set; }

    /// <summary>Whether it begins as soon as it is in the game playing - as the game starts, or as its entity comes in or
    /// is enabled; else when the game's code asks. Its entity disabled or taken out, it stops.</summary>
    [Bindable]
    public partial bool PlaysOnStart { get; set; }

    /// <summary>Whether it is heard from where its entity is - quieter far off, from its side, its pitch shifted as it
    /// moves -; else as it is, the same everywhere: music, a voice over.</summary>
    [Bindable]
    public partial bool IsSpatial { get; set; }

    /// <summary>In metres: up to how far it is heard as loud as it is. More than 0.</summary>
    [Bindable]
    public partial float NearDistance { get; set; }

    /// <summary>In metres: from how far it gets no quieter. Not less than <see cref="NearDistance"/>.</summary>
    [Bindable]
    public partial float FarDistance { get; set; }

    /// <summary>Whether it goes on while the game is paused: a menu's sounds. Else it pauses with the game.</summary>
    [Bindable]
    public partial bool PlaysWhilePaused { get; set; }
}
