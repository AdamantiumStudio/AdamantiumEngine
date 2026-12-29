using System;
using Adamantium.Core;
using Adamantium.Core.Collections;
using Adamantium.ECS.Components;

namespace Adamantium.ECS;

/// <summary>
/// One scene of a world: its own roots, cameras and one-of-a-kind objects. A world holds any number of them; whatever
/// shows or runs a scene - an output and its processor - works with that one alone, and nothing walks every scene.
/// Made by <see cref="EntityWorld.CreateScene(string)"/>; a world always has its <see cref="EntityWorld.MainScene"/>.
/// </summary>
public sealed class Scene
{
    private IPlayerControlled _playerControlled;

    internal Scene(EntityWorld world, string name, UInt128 uid)
    {
        World = world;
        Name = name;
        Uid = uid;
        Roots = new TrackingCollection<Entity>();
        RootEntities = new ReadOnlyTrackingCollection<Entity>(Roots);
        Cameras = new EntityGroup(nameof(Cameras));
        Components = new SceneComponents(this);
        Index = new SceneIndex();
        Selection = new Selection();
        Satellites = new Satellites();
    }

    /// <summary>The scene's own id - not one of an entity.</summary>
    public UInt128 Uid { get; }

    public string Name { get; set; }

    public EntityWorld World { get; }

    /// <summary>The roots of the scene's trees: its entities with no owner, raising a change as they are added and
    /// removed, so a view can bind to them. One given an owner becomes a branch of its owner's tree and leaves them,
    /// and comes back once it has none. The changes come on the world's thread.</summary>
    public ReadOnlyTrackingCollection<Entity> RootEntities { get; }

    /// <summary>The scene's cameras, wherever they hang in its trees: an entity joins as its tree joins the scene or as a
    /// camera is added to it, and leaves with its tree or its last camera; updated by <see cref="Components"/>, on the
    /// world's thread.</summary>
    public EntityGroup Cameras { get; }

    /// <summary>The scene's components by type: selections of one type or two without walking the trees.</summary>
    public SceneComponents Components { get; }

    /// <summary>Where the meshes of the scene stand, set by whoever walks its transforms while it is shown.</summary>
    public SceneIndex Index { get; }

    /// <summary>What is selected in the scene: each scene its own.</summary>
    public Selection Selection { get; }

    /// <summary>The scene's time and how its frame is brought to the screen.</summary>
    public SceneEnvironment Environment { get; } = new();

    /// <summary>The full name of the HUD the scene starts with - drawn over all its views show -, a type of the game's
    /// code; null for the one the game starts with in any scene.</summary>
    public string Hud { get; set; }

    /// <summary>What the player is in charge of: the one component of the scene's asking for the player
    /// (<see cref="IPlayerControlled.IsPlayerControlled"/>). One coming into the scene while the player is in charge of
    /// another asks no more. Null when none asks. On the world's thread.</summary>
    public IPlayerControlled PlayerControlled
    {
        get
        {
            if (!IsAsking(_playerControlled) || !PoolWalk.IsEnabledWithOwners(_playerControlled.Owner))
            {
                _playerControlled = FindAsking();
            }

            return _playerControlled;
        }
    }

    /// <summary>Puts the player in charge of <paramref name="chosen"/>, a component of the scene's, or of nothing for
    /// null: it asks for the player from now on, and the others no more. On the world's thread.</summary>
    public void PutPlayerInChargeOf(IPlayerControlled chosen)
    {
        _playerControlled = chosen;
        foreach (var other in Components.Of<IPlayerControlled>())
        {
            if (other != chosen && other.IsPlayerControlled)
            {
                other.IsPlayerControlled = false;
            }
        }

        if (chosen is { IsPlayerControlled: false })
        {
            chosen.IsPlayerControlled = true;
        }
    }

    public Camera GameCamera
    {
        get
        {
            foreach (var camera in Components.Of<Camera>())
            {
                if (camera.IsGameCamera)
                {
                    return camera;
                }
            }

            return null;
        }
        set
        {
            foreach (var other in Components.Of<Camera>())
            {
                if (other != value && other.IsGameCamera)
                {
                    other.IsGameCamera = false;
                }
            }

            if (value is { IsGameCamera: false })
            {
                value.IsGameCamera = true;
            }
            else if (value != null)
            {
                RaiseGameCameraChanged();
            }
        }
    }

    /// <summary>Raised as a camera becomes <see cref="GameCamera"/>, on the world's thread.</summary>
    public event EventHandler GameCameraChanged;

    internal void RaiseGameCameraChanged() => GameCameraChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>The scene's other one-of-a-kind objects - its lights.</summary>
    public Satellites Satellites { get; }

    /// <summary>Whether a game plays the scene: from its <see cref="GameRun"/>'s start to its stop. What only the game
    /// shows - its HUD - is shown while it is.</summary>
    public bool IsPlayed { get; internal set; }

    /// <summary>Whether the scene is gone from its world: removed, with its trees.</summary>
    public bool IsRemoved { get; internal set; }

    /// <summary>What changes in the scene while it is recorded - for putting it back as it was.</summary>
    public SceneChanges Changes { get; } = new();

    /// <summary>Raised once, as the scene is removed from its world - for what serves it alone to let go.</summary>
    public event EventHandler Removed;

    internal void RaiseRemoved() => Removed?.Invoke(this, EventArgs.Empty);

    internal TrackingCollection<Entity> Roots { get; }

    public override string ToString() => Name;

    private IPlayerControlled FindAsking()
    {
        foreach (var component in Components.Of<IPlayerControlled>())
        {
            if (IsAsking(component))
            {
                return component;
            }
        }

        return null;
    }

    private bool IsAsking(IPlayerControlled component) =>
        component is { IsPlayerControlled: true, IsEnabled: true, Owner: { } owner } && owner.Scene == this;
}
