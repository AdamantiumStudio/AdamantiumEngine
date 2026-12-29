using System;
using System.Collections.Generic;
using System.Linq;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.ECS.Physics;
using Adamantium.Graphics.Core.Models;
using Adamantium.Mathematics;
using Adamantium.Multiverse;
using Serilog;

namespace Adamantium.Engine.Scenes;

/// <summary>
/// Writes what stands in a scene of a world into a <see cref="SceneFile"/>, with the scene's id: a model's root - an entity naming its asset
/// (<see cref="Entity.Source"/>) - as the model, where and which way, nothing of its parts; a light, a camera, a spawn
/// point, a group or an empty entity, a procedural shape by its recipe, whole; the game's components on any of them.
/// What stands inside something the scene does not keep - a model's part - is written in the nearest entry it stands
/// in, placed as it stands. The cameras the universe's outputs own are the editor's view, not the scene's, and are left
/// out, as is whatever else stands in the scene, and what was taken out and leaves with the next frame. Called on the
/// world's thread, after the world took in what was added.
/// </summary>
public static class SceneCapture
{
    // Degrees written to this many decimals: turned to radians and back in floats, a whole angle comes back a hair off.
    private const int AngleDecimals = 4;

    /// <summary>Whether the scene keeps <paramref name="entity"/> as an entry of its own - a model's root, a light, a
    /// camera, a spawn point, a group, an empty entity or a shape - and so keeps the game's components on it; a model's
    /// part is not saved, nor one that is transient or stands under one.</summary>
    public static bool IsSaved(Entity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return !IsTransientInTree(entity) && Entry(entity, [], withPhysics: false) != null;
    }

    // Whether the entity or an owner above it is transient.
    private static bool IsTransientInTree(Entity entity)
    {
        for (var at = entity; at != null; at = at.Owner)
        {
            if (at.IsTransient)
                return true;
        }

        return false;
    }

    /// <summary>Writes all the scene keeps, each entity where it stands - or where <paramref name="stands"/> has it.</summary>
    public static SceneFile Capture(Scene source, IReadOnlyDictionary<Entity, TransformState> stands = null)
    {
        ArgumentNullException.ThrowIfNull(source);

        var scene = new SceneFile
        {
            Uid = source.Uid, Environment = SceneEnvironmentEntry.Of(source.Environment), Hud = source.Hud,
        };
        Write(scene, source.World, source.RootEntities, stands);
        return scene;
    }

    /// <summary>Writes only <paramref name="entities"/> of one scene and what stands in them, each where it stands in the world.</summary>
    public static SceneFile Capture(IReadOnlyList<Entity> entities)
    {
        ArgumentNullException.ThrowIfNull(entities);

        var scene = new SceneFile();
        var tops = new List<Entity>(entities.Count);
        foreach (var entity in entities)
        {
            if (!IsTransientInTree(entity) && !StandsInAnother(entity, entities) && !tops.Contains(entity))
                tops.Add(entity);
        }

        if (tops.Count > 0)
            Write(scene, tops[0].Scene.World, tops, null);

        return scene;
    }

    /// <summary>Writes <paramref name="entity"/> and what stands in it, where it stands in its owner, with the parts of
    /// every model.</summary>
    internal static SceneFile CaptureTree(Entity entity)
    {
        var scene = new SceneFile();
        Write(scene, entity.Scene.World, [entity], null, entity.Owner, withParts: true);
        return scene;
    }

    private static bool StandsInAnother(Entity entity, IReadOnlyList<Entity> entities)
    {
        for (var owner = entity.Owner; owner != null; owner = owner.Owner)
        {
            for (var i = 0; i < entities.Count; i++)
            {
                if (entities[i] == owner)
                    return true;
            }
        }

        return false;
    }

    private static void Write(SceneFile scene, EntityWorld world, IReadOnlyList<Entity> tops,
        IReadOnlyDictionary<Entity, TransformState> stands, Entity under = null,
        bool withParts = false)
    {
        var ownCameras = new HashSet<Camera>();
        if (world.Satellites.TryGet(out IUniverse universe))
        {
            foreach (var output in universe.Outputs)
            {
                if (output.OwnCamera != null) ownCameras.Add(output.OwnCamera);
            }
        }

        var stack = new Stack<Visit>();
        for (var i = tops.Count - 1; i >= 0; i--)
        {
            stack.Push(new Visit(tops[i], under, withParts));
        }

        var entities = world.EntityManager;
        while (stack.Count > 0)
        {
            var visit = stack.Pop();
            var entity = visit.Entity;
            var placed = visit.Placed;
            var inPrefab = visit.InPrefab;

            // Taken out and leaving with the next frame - as a view's own camera, its view gone - or made again whenever it
            // is needed: left out with its tree.
            if (entities.IsBeingRemoved(entity) || entity.IsTransient)
            {
                continue;
            }

            var entry = Entry(entity, ownCameras);
            if (entry != null)
            {
                entry.Parent = placed?.Uid;
                if (stands != null && stands.TryGetValue(entity, out var stood))
                {
                    entry.Position = stood.Position;
                    // A camera's entry holds its view, not its entity's turn.
                    if (entry is not SceneCamera)
                        entry.Rotation = stood.Rotation;
                }

                if (entity.Owner != placed)
                {
                    PlaceIn(entry, entity, placed);
                }

                scene.Add(entry);
                AddComponents(scene, entity);
                inPrefab |= AddPrefab(scene, entity, entry);
                if (inPrefab && entry is SceneModel)
                    scene.Parts[entity.Uid] = IdMap.PartsOf(entity);

                placed = entity;
            }
            else if (SceneComponents.HasSaved(entity))
            {
                Log.Logger.Warning("Scene: {Name} is nothing the scene keeps; the components on it are not saved",
                    entity.Name);
            }

            for (var i = entity.Dependencies.Count - 1; i >= 0; i--)
            {
                stack.Push(new Visit(entity.Dependencies[i], placed, inPrefab));
            }
        }
    }

    // An entity still to write, the nearest entry it stands in - null for none - and whether the parts of the models in it
    // are written down: what a copy of a prefab says of them is compared with the prefab.
    private readonly record struct Visit(Entity Entity, Entity Placed, bool InPrefab);

    // Which prefab the entity is the root of a copy of; whether of one.
    private static bool AddPrefab(SceneFile scene, Entity entity, ScenePlacement entry)
    {
        if (entity.GetComponent<PrefabCopy>() is not { } copy)
            return false;

        if (copy.Held is { } held)
        {
            foreach (var heldEntry in held.Entries().Concat(held.Prefabs))
                scene.Add(heldEntry);

            scene.Components.AddRange(held.Components);
        }

        if (copy.Missing != null)
            return false;

        scene.Prefabs.Add(new ScenePrefab
        {
            Uid = entry.Uid, Name = entry.Name, Parent = entry.Parent, Position = entry.Position,
            Rotation = entry.Rotation, IsEnabled = entry.IsEnabled, Asset = copy.Asset, IsWhole = true,
            Source = copy.Prefab
        });
        return true;
    }

    private static ScenePlacement Entry(Entity entity, HashSet<Camera> ownCameras, bool withPhysics = true)
    {
        ScenePlacement entry;
        if (entity.GetComponent<PrefabCopy>()?.Missing is { } missing)
        {
            entry = new ScenePrefab { Asset = missing.Asset, Changes = missing.Changes, Removed = missing.Removed };
        }
        else if (!string.IsNullOrEmpty(entity.Source))
        {
            entry = new SceneModel { Asset = entity.Source, Scale = entity.Transform.ScaleFactor };
        }
        else if (entity.GetComponent<Light>() is { } light)
        {
            entry = new SceneLight
            {
                Type = light.Type, IsLightEnabled = light.IsEnabled,
                Color = light.Color, Intensity = light.Intensity, Range = light.Range,
                InnerSpotAngle = Degrees(light.InnerSpotAngle), OuterSpotAngle = Degrees(light.OuterSpotAngle),
                Shadows = light.IsWithShadows, SourceRadius = light.SourceRadius,
                SourceAngle = Degrees(light.SourceAngle)
            };
        }
        else if (entity.GetComponent<Camera>() is { } camera)
        {
            if (ownCameras.Contains(camera)) return null;

            var placedCamera = new SceneCamera
            {
                Uid = entity.Uid, Name = entity.Name ?? "", Position = entity.Transform.Position,
                // A camera's own rotation is its view, the opposite turn of the way it faces; a free one under an
                // entity is written as it is turned in that.
                Rotation = entity.Owner != null && camera.Type == Graphics.Core.CameraType.Free
                    ? entity.Transform.Rotation
                    : QuaternionF.Conjugate(camera.Rotation).As<double>(),
                Type = camera.Type, Projection = camera.ProjectionType, FieldOfView = camera.Fov,
                Near = camera.ZNear, Far = camera.ZFar, OrthoScale = camera.OrthoScale,
                Distance = camera.Type.IsThirdPerson() && camera.Radius > 0 ? camera.Radius : 0,
                ReturnsOnItsOwn = camera.ReturnsOnItsOwn, IsGameCamera = camera.IsGameCamera,
                IsEnabled = entity.IsEnabled
            };
            return placedCamera;
        }
        else if (entity.ContainsComponent<SpawnPoint>())
        {
            entry = new SceneSpawnPoint();
        }
        else if (entity.GetComponent<ProceduralShape>() is { } shape)
        {
            var material = entity.GetComponent<Material>();
            var placedShape = new SceneShape
            {
                Type = shape.GetType().FullName,
                Color = material?.DiffuseColor ?? Material.DefaultDiffuseColor,
                AlphaMode = material?.AlphaMode ?? AlphaMode.Opaque,
                Scale = entity.Transform.ScaleFactor
            };
            if (material != null)
            {
                placedShape.AlphaCutoff = material.AlphaCutoff;
                placedShape.Faces = material.Faces;
                placedShape.Lighting = material.Lighting;
                placedShape.Metalness = material.MetallicFactor;
                placedShape.Roughness = material.RoughnessFactor;
            }
            ComponentFields.Write(shape, typeof(ActivatableComponent), placedShape.Values, SceneShape.OwnAttributes);
            entry = placedShape;
        }
        else if (entity.GetComponent<UnloadedShape>() is { } unloaded)
        {
            var copied = new SceneShape
            {
                Type = unloaded.Entry.Type, Color = unloaded.Entry.Color, AlphaMode = unloaded.Entry.AlphaMode,
                AlphaCutoff = unloaded.Entry.AlphaCutoff, Faces = unloaded.Entry.Faces,
                Lighting = unloaded.Entry.Lighting, Metalness = unloaded.Entry.Metalness,
                Roughness = unloaded.Entry.Roughness,
                Scale = entity.Transform.ScaleFactor
            };
            copied.Values.AddRange(unloaded.Entry.Values);
            // Nothing made of it to read them from: taken as read.
            copied.Body = unloaded.Entry.Body;
            copied.Collider = unloaded.Entry.Collider;
            copied.Joints = unloaded.Entry.Joints;
            entry = copied;
        }
        else if (entity.ContainsComponent<Marker>())
        {
            entry = new SceneMarker
            {
                Kind = entity.IconKey == EntityIconKeys.Group ? SceneMarkerKind.Group : SceneMarkerKind.Empty
            };
        }
        else
        {
            return null;
        }

        entry.Uid = entity.Uid;
        entry.Name = entity.Name ?? "";
        entry.Position = entity.Transform.Position;
        entry.Rotation = entity.Transform.Rotation;
        entry.IsEnabled = entity.IsEnabled;
        if (withPhysics && entry is not SceneLight && entity.GetComponent<UnloadedShape>() == null)
        {
            CapturePhysics(entity, entry);
        }

        return entry;
    }

    // Its rigid body, and a shape's collider where it is not the one its template makes. A model's root takes its
    // colliders from its parts, which the model's edits keep; a marker and a spawn point have no mesh to fit one to.
    private static void CapturePhysics(Entity entity, ScenePlacement entry)
    {
        if (entity.GetComponent<RigidBody>() is { } body)
        {
            entry.Body = SceneBody.From(PhysicsParts.BodyOf(body));
        }

        // Joints between the scene's own entries; a model's part keeps its own in the model's edits.
        foreach (var joint in entity.GetComponents<Joint>())
        {
            (entry.Joints ??= []).Add(SceneJoint.From(PhysicsParts.JointOf(joint, null), joint.ConnectedBody?.Uid));
        }

        if (entry is not SceneShape || entity.GetComponent<ProceduralShape>() is not { } shape
            || PhysicsParts.TemplateColliderOf(shape) is not { } template)
        {
            return;
        }

        var collider = entity.GetComponent<Collider>();
        var kind = PhysicsParts.KindOf(collider);
        var sizes = collider?.GetShape();
        var traits = PhysicsParts.TraitsOf(collider);
        if (kind != PhysicsParts.KindOf(template) || sizes != template.GetShape() || traits != null)
        {
            entry.Collider = new SceneCollider { Kind = kind, Shape = sizes, Traits = traits };
        }
    }

    // Places the entry in placed - null for the scene itself - as the entity stands, through the entities between them
    // that the scene does not keep.
    private static void PlaceIn(ScenePlacement entry, Entity entity, Entity placed)
    {
        var position = entry.Position;
        var rotation = entry.Rotation;
        var scale = Vector3F.One;
        for (var each = entity.Owner; each != null && each != placed; each = each.Owner)
        {
            var transform = each.Transform;
            // A place in the entity's own frame, turned and scaled into its parent's: in double, as near its origin.
            var scaled = position.ToVector() * transform.Scale.As<double>();
            position = transform.Position + Vector3.Transform(scaled, transform.Rotation);
            rotation = transform.Rotation * rotation;
            scale *= transform.Scale;
        }

        entry.Position = position;
        entry.Rotation = rotation;
        if (entry is SceneModel model)
            model.Scale *= scale;
        else if (entry is SceneShape shape)
            shape.Scale *= scale;
    }

    private static float Degrees(float radians) => MathF.Round(float.RadiansToDegrees(radians), AngleDecimals);

    private static void AddComponents(SceneFile scene, Entity entity)
    {
        foreach (var component in entity.Components)
        {
            if (component is UnloadedComponents unloaded)
            {
                foreach (var unloadedEntry in unloaded.Entries)
                {
                    scene.Components.Add(unloadedEntry.CopyOn(entity.Uid));
                }
            }
            else if (component is Component loaded && SceneComponents.IsSaved(loaded.GetType()))
            {
                scene.Components.Add(SceneComponents.Write(loaded, entity.Uid));
            }
        }
    }
}
