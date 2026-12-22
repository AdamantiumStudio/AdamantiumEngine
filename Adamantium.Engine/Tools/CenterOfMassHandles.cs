using Adamantium.DarkMatter;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.ECS.Components.Extensions;
using Adamantium.Engine.Templates.Tools;
using Adamantium.Mathematics;

namespace Adamantium.Engine.Tools;

/// <summary>
/// A dynamic body's center of mass as a mark in the scene, in front of the body: pale at its colliders' middle until it is
/// placed by hand, then with an arrow along each of the entity's own axes. The mark is dragged across the view, an arrow
/// along its axis, the body staying where it is; dragged, the center is placed by hand from then on. None while a game
/// plays the scene.
/// </summary>
public class CenterOfMassHandles : Handles
{
    private const float Pale = 0.55f;

    private readonly Entity right;
    private readonly Entity up;
    private readonly Entity forward;
    private readonly Entity center;
    private readonly Material[] marks;
    private WorldPosition anchor;
    private Vector3F direction;
    private bool alongAxis;
    private float startAlong;
    private Vector3F startOffset;

    public CenterOfMassHandles()
        : base(new CenterOfMassTemplate().BuildEntity(null, nameof(CenterOfMassHandles)))
    {
        Pixels = 60;
        right = Shape.Get("RightAxis");
        up = Shape.Get("UpAxis");
        forward = Shape.Get("ForwardAxis");
        center = Shape.Get("Center");
        marks =
        [
            center.GetComponent<Material>(), Shape.Get("FirstQuarter").GetComponent<Material>(),
            Shape.Get("SecondQuarter").GetComponent<Material>()
        ];
    }

    /// <summary>Whether the center is dragged; if not, its mark is only shown.</summary>
    public bool CanDrag { get; set; } = true;

    public override bool AppliesTo(Entity target) =>
        target is { Scene: not { IsPlayed: true } } && target.GetComponent<RigidBody>() is { Kind: BodyKind.Dynamic };

    public override void Place(Entity target, Camera camera)
    {
        var body = target.GetComponent<RigidBody>();
        var at = CenterInWorld(target, body);
        var axes = OwnAxes(target);
        var scale = Pixels * UnitsPerPoint(camera, at);
        PlaceShape(camera, at, axes, scale);

        var showsArms = CanDrag && body.HasCenterOfMass;
        ShowArm(right, showsArms, camera);
        ShowArm(up, showsArms, camera);
        ShowArm(forward, showsArms, camera);
        if (showsArms)
        {
            HideArmsFacingEye(right, up, forward, axes, at, camera);
        }

        var facing = Matrix4x4.CreateScale<float>(scale)
                     * Matrix4x4.CreateFromQuaternion<float>(FacingCamera(camera))
                     * Matrix4x4.CreateTranslation<float>(InRender(at, camera));
        center.TraverseInDepth(part => PlacePart(part, facing, camera));
        foreach (var mark in marks)
        {
            mark.Transparency = body.HasCenterOfMass ? 1 : Pale;
        }
    }

    public override PickHit Pick(in PickRay ray, float aperture) => CanDrag ? base.Pick(ray, aperture) : default;

    public override void BeginDrag(Entity target, Entity handle, in PickRay ray)
    {
        anchor = CenterInWorld(target, target.GetComponent<RigidBody>());
        var origin = InRender(anchor, ray.Camera);
        alongAxis = !IsPartOf(handle, center);
        if (alongAxis)
        {
            direction = Axis(OwnAxes(target), IsPartOf(handle, right) ? Vector3F.UnitX
                : IsPartOf(handle, up) ? Vector3F.UnitY
                : Vector3F.UnitZ);
            AlongLine(ray.Ray, origin, direction, out startAlong);
            return;
        }

        direction = Vector3F.Normalize(ray.Camera.Forward.As<float>());
        OnPlane(ray.Ray, origin, direction, out var hit);
        startOffset = hit - origin;
    }

    public override void Drag(Entity target, in PickRay ray)
    {
        var origin = InRender(anchor, ray.Camera);
        Vector3F moved;
        if (alongAxis)
        {
            if (!AlongLine(ray.Ray, origin, direction, out var along))
            {
                return;
            }

            moved = direction * (along - startAlong);
        }
        else
        {
            if (!OnPlane(ray.Ray, origin, direction, out var hit))
            {
                return;
            }

            moved = hit - origin - startOffset;
        }

        var world = target.Transform.GetWorldMatrix();
        // Flattened, the entity has no place of its own for a point off it.
        if (world.Determinant() == 0)
        {
            return;
        }

        var own = Vector3<double>.TransformCoordinate((anchor + moved.As<double>()).ToVector(), Matrix4x4<double>.Invert(world));
        new BodyCenter(true, own.As<float>()).ApplyTo(target.GetComponent<RigidBody>());
    }

    public override void Highlight(Entity handle)
    {
        base.Highlight(handle == null ? null
            : IsPartOf(handle, right) ? right
            : IsPartOf(handle, up) ? up
            : IsPartOf(handle, forward) ? forward
            : center);
    }

    private static WorldPosition CenterInWorld(Entity target, RigidBody body) => new(Vector3<double>.TransformCoordinate(
        body.ComputedCenterOfMass.As<double>(), target.Transform.GetWorldMatrix()));

    private static QuaternionF OwnAxes(Entity target) =>
        RotationInWorld(target, target.Transform.Rotation.As<float>());

    private static void ShowArm(Entity arm, bool shows, CameraBase camera) =>
        arm.TraverseInDepth(part => part.Transform.GetMetadata(camera).Enabled = shows);
}
