using Adamantium.ECS;
using Adamantium.ECS.Components;

namespace Adamantium.Engine.Tools;

/// <summary>What the editor's gestures change on an entity, as it stood at one moment: its transform, the reach of its
/// light when it is one, how its camera looks when it is one, and the numbers its components place it by.</summary>
/// <param name="Transform">The entity's transform.</param>
/// <param name="Light">Its light's reach; null for an entity with no light.</param>
/// <param name="Camera">Its camera's pose; null for an entity with no camera.</param>
/// <param name="Placements">The numbers of its <see cref="IPlacesEntity"/> components.</param>
public readonly record struct EditedState(TransformState Transform, LightReach? Light, CameraPose? Camera,
    EntityPlacements Placements)
{
    /// <summary>How <paramref name="entity"/> stands now.</summary>
    public static EditedState Of(Entity entity)
    {
        var light = entity.GetComponent<Light>();
        var camera = entity.GetComponent<Camera>();
        return new EditedState(entity.Transform.State, light == null ? null : LightReach.Of(light),
            camera == null ? null : CameraPose.Of(camera), EntityPlacements.Of(entity));
    }

    /// <summary>Puts <paramref name="entity"/> as this state has it where it differs from <paramref name="from"/> - the
    /// state a step takes it from - on the world's thread; what the step did not change is left as it is.</summary>
    public void ApplyTo(Entity entity, EditedState from)
    {
        if (Transform != from.Transform || Placements != from.Placements)
        {
            entity.Transform.State = Transform;
            // After the transform, which the numbers have the last word over: theirs may have gone on since.
            Placements.Restore();
        }

        if (Light is { } reach && Light != from.Light && entity.GetComponent<Light>() is { } light)
        {
            reach.ApplyTo(light);
        }

        if (Camera is { } pose && from.Camera is { } fromPose && entity.GetComponent<Camera>() is { } camera)
        {
            pose.ApplyTo(camera, fromPose);
        }

        entity.NotifyUpdated();
    }
}
