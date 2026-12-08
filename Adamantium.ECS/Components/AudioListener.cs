using Adamantium.MVVM;

namespace Adamantium.ECS.Components;

/// <summary>Where a game is heard from - its ears - while it plays: its entity's place, the way its right points, and how
/// it moves. One hears at a time: turning one on - or adding one on to an entity in a scene - turns the others there off;
/// of several on all the same, an entity copied with its listener, say, the first found hears. With none on, the game is
/// heard from its active camera.</summary>
[ViewModel]
[InspectorComponent(ComponentGroups.Audio, Icon = "AudioListenerIcon")]
public partial class AudioListener : Component
{
    public AudioListener()
    {
        IsActive = true;
    }

    /// <summary>Whether the game is heard from here.</summary>
    [Bindable]
    public partial bool IsActive { get; set; }

    partial void OnIsActiveChanged(bool value)
    {
        if (value)
            TurnOthersOff();
    }

    // One on, put into a scene, is the one heard there.
    protected override void OnOwnerChanged(Entity oldOwner, Entity newOwner)
    {
        base.OnOwnerChanged(oldOwner, newOwner);
        if (IsActive)
            TurnOthersOff();
    }

    private void TurnOthersOff()
    {
        if (Owner?.Scene is not { } scene)
            return;

        foreach (var other in scene.Components.Of<AudioListener>())
        {
            if (other != this)
                other.IsActive = false;
        }
    }
}
