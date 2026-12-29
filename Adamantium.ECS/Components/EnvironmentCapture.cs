using Adamantium.Graphics;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.ECS.Components;

/// <summary>The scene around its entity captured into a cube: the PBR surfaces inside its box take their light and
/// reflections from it instead of from the skybox. The box is centered on the entity and turned with it. Captured when it
/// comes into a scene, again when its entity moves or its range or resolution change, and when <see cref="Capture"/>
/// asks.</summary>
[ViewModel]
[InspectorComponent(ComponentGroups.Environment, Icon = EntityIconKeys.EnvironmentCapture)]
public sealed partial class EnvironmentCapture : ActivatableComponent
{
    public EnvironmentCapture()
    {
        Size = new Vector3F(10f, 10f, 10f);
        BlendDistance = 1f;
        Resolution = 128;
        Range = 10f;
    }

    /// <summary>The box the capture lights, in meters along the entity's axes.</summary>
    [Bindable]
    public partial Vector3F Size { get; set; }

    /// <summary>How far in from the box's faces the capture gives way to what lies around it, in meters.</summary>
    [Bindable]
    public partial float BlendDistance { get; set; }

    /// <summary>The side of each face of the cube, in pixels.</summary>
    [Bindable]
    public partial uint Resolution { get; set; }

    /// <summary>How far from the entity the scene is captured, in meters: farther off, the skybox shows.</summary>
    [Bindable]
    public partial float Range { get; set; }

    /// <summary>How many times the capture has been asked for again: a cube taken before the last ask is taken anew.
    /// </summary>
    public uint CaptureRequests { get; private set; }

    // The renderer's, not saved in the scene's file: the cube last captured, the light and reflection cubes drawn from
    // it, what it was captured with, and the timeline the frame that drew them signals at CapturedValue - a view on
    // another queue waits for it.
    internal TextureCube Snapshot { get; set; }

    internal TextureCube Irradiance { get; set; }

    internal TextureCube Reflection { get; set; }

    internal uint CapturedRequests { get; set; }

    internal WorldPosition CapturedAt { get; set; }

    internal TimelineSemaphore Timeline { get; set; }

    internal ulong CapturedValue { get; set; }

    /// <summary>Asks for the scene to be captured again, the next frame a view draws it.</summary>
    public void Capture() => CaptureRequests++;

    // The cubes, once no frame in flight - on any queue - reads them; a capture taken again draws into new ones.
    internal void RetireCubes()
    {
        Retire(Snapshot);
        Retire(Irradiance);
        Retire(Reflection);
        Snapshot = null;
        Irradiance = null;
        Reflection = null;
    }

    // The cubes and the timeline, each once no frame in flight reads it - unless its device went first, taking it.
    internal void ReleaseCubes()
    {
        RetireCubes();
        Retire(Timeline);
        Timeline = null;
        CapturedValue = 0;
    }

    partial void OnRangeChanged(float value) => Capture();

    partial void OnResolutionChanged(uint value) => Capture();

    // An entity with nothing else of its own is shown as a capture while it has one; one that leaves its entity lets go
    // of its cubes.
    protected override void OnOwnerChanged(Entity oldOwner, Entity newOwner)
    {
        base.OnOwnerChanged(oldOwner, newOwner);
        if (oldOwner != null)
        {
            ReleaseCubes();
        }

        if (oldOwner is { IconKey: EntityIconKeys.EnvironmentCapture })
        {
            oldOwner.IconKey = EntityIconKeys.Entity;
        }

        if (newOwner is { IconKey: null or EntityIconKeys.Entity })
        {
            newOwner.IconKey = EntityIconKeys.EnvironmentCapture;
        }
    }

    private static void Retire(GraphicsResource resource)
    {
        if (resource is { IsDisposed: false })
        {
            resource.GraphicsDevice.AddToDeferDisposeQueue(resource);
        }
    }
}
