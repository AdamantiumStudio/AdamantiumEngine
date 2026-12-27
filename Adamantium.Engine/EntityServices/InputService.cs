using System;
using System.Collections.Generic;
using System.Globalization;
using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.ECS.Components;
using Adamantium.ECS.Components.Extensions;
using Adamantium.Engine.Tools;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;
using Adamantium.Graphics.Core;
using Adamantium.Imaging;
using Adamantium.Mathematics;

namespace Adamantium.Engine.EntityServices;

public class InputService : EntityService
{
    private const double ZoomNotchesPerMeter = 8;
    private const float PinchNotchesPerDoubling = 4;

    // Far from every surface the keys reach the nearest in this many seconds.
    private const double SecondsToSurface = 2;

    // In how many steps to the middle of the view something is looked for, with nothing under the pointer.
    private const int StepsToMiddle = 8;

    // Mouse look turns by the distance moved, not by time: the turn a pixel gave at a 120 Hz frame.
    private const float LookPerPixel = 1f / 120;

    private Entity userControlledEntity;
    //private AudioManager audioManager;
    // What is selected in the scene the keys work in: of the output taking the keyboard.
    private Selection Selection => (observatory.KeyboardScene ?? EntityWorld.MainScene).Selection;
    private Observatory observatory;
    private readonly InputAction move;
    private readonly InputAction rise;
    private readonly InputAction turn;
    private readonly InputAction roll;
    private readonly InputAction look;
    private readonly InputAction orbit;
    private readonly InputAction orbitPan;
    private readonly InputAction slide;
    private readonly InputAction zoom;
    private readonly InputAction twist;
    private readonly InputAction slowerTurn;
    private readonly InputAction fasterTurn;
    private readonly InputAction faster;
    private readonly InputAction slower;
    private readonly InputAction fasterDrag;
    private readonly InputAction slowerDrag;
    private readonly InputAction lessSensitive;
    private readonly InputAction moreSensitive;
    private readonly InputAction freeCamera;
    private readonly InputAction follow;
    private readonly InputAction followAlt;
    private readonly InputAction followLocked;
    private readonly InputAction lookBack;
    private readonly InputAction returnBehind;
    private readonly InputAction returnOnItsOwn;
    private readonly InputAction wireframe;
    private readonly InputAction screenshot;
    private bool panning;
    private Vector2F panFrom;
    private Camera panCamera;
    private double panDepth;
    private bool sliding;
    private Camera slideCamera;
    private double slideDepth;
    private bool orbiting;
    private Camera orbitCamera;
    private Vector2F orbitedFrom;
    private WorldPosition orbitedTo;
    private QuaternionF orbitedRotation;
    private bool orbitingByPan;
    private const double SteeringQuietSeconds = 0.3;
    private Camera _steered;
    private EditedState _steeredBefore;
    private double _steeringQuietFor;
    // The longest a frame counts for in a glide, in seconds: one after a pause makes no jump.
    private const double LongestGlideFrame = 0.05;
    private readonly ZoomGlide _zoomGlide = new();
    private Camera _zoomCamera;
    // Where the pointer was as the wheel was turned; none with no pointer to go by.
    private Vector2F? _zoomPixel;
    // What was under it, out in the world; none over nothing.
    private WorldPosition? _zoomPoint;
    private WorldPosition _zoomedTo;
    // Asks a universe that draws only on change for frames.
    private readonly IUniverseWatcher _frames;
    // What the player was last in charge of in each scene played: its cameras go along to the next.
    private readonly Dictionary<Scene, IPlayerControlled> _inCharge = new(ReferenceEqualityComparer.Instance);

    public InputService(EntityWorld world) : base(world)
    {
        observatory = EntityWorld.Satellites.Get<Observatory>();
        EntityWorld.Satellites.TryGet(out _frames);
        EntityWorld.EntityManager.EntityRemoved += EntityManagerEntityRemoved;
        //audioManager = new AudioManager();

        CameraActions = new InputActionMap("Camera");
        move = CameraActions.Add("Move", InputActionType.Vector,
            InputBinding.Vector(Key(Keys.W), Key(Keys.S), Key(Keys.A), Key(Keys.D)),
            InputBinding.Stick(Pad(GamepadAxis.LeftStickX), Pad(GamepadAxis.LeftStickY)));
        rise = CameraActions.Add("Rise", InputActionType.Axis, InputBinding.Axis(Key(Keys.E), Key(Keys.Q)));
        turn = CameraActions.Add("Turn", InputActionType.Vector,
            InputBinding.Vector(Key(Keys.UpArrow), Key(Keys.DownArrow), Key(Keys.LeftArrow), Key(Keys.RightArrow)),
            InputBinding.Vector(Key(Keys.NumPad8), Key(Keys.NumPad5), Key(Keys.NumPad4), Key(Keys.NumPad6)),
            InputBinding.Stick(Pad(GamepadAxis.RightStickX), Pad(GamepadAxis.RightStickY), scaleY: -1));
        roll = CameraActions.Add("Roll", InputActionType.Axis,
            InputBinding.Axis(Key(Keys.PageDown), Key(Keys.PageUp)),
            InputBinding.Axis(Pad(GamepadAxis.RightTrigger), Pad(GamepadAxis.LeftTrigger)));
        look = CameraActions.Add("Look", InputActionType.Vector,
            InputBinding.Stick(InputControl.Mouse(MouseAxis.DeltaX), InputControl.Mouse(MouseAxis.DeltaY),
                modifiers: InputControl.Mouse(MouseButton.Right)),
            InputBinding.Stick(InputControl.Gesture(GestureAxis.PanX), InputControl.Gesture(GestureAxis.PanY)));
        // The same drag with Alt held: about the point under the pointer instead of about the camera itself.
        orbit = CameraActions.Add("Orbit", InputActionType.Vector,
            InputBinding.Stick(InputControl.Mouse(MouseAxis.DeltaX), InputControl.Mouse(MouseAxis.DeltaY),
                modifiers: [InputControl.Mouse(MouseButton.Right), Key(Keys.Alt)]));
        // And the fingers' pan with Alt held, for a trackpad, which has no right button to drag with.
        orbitPan = CameraActions.Add("OrbitPan", InputActionType.Vector,
            InputBinding.Stick(InputControl.Gesture(GestureAxis.PanX), InputControl.Gesture(GestureAxis.PanY),
                modifiers: Key(Keys.Alt)));
        // And with Shift held, the camera slides in the screen's plane, as the middle button drags it: a trackpad has no
        // middle button.
        slide = CameraActions.Add("Slide", InputActionType.Vector,
            InputBinding.Stick(InputControl.Gesture(GestureAxis.PanX), InputControl.Gesture(GestureAxis.PanY),
                modifiers: Key(Keys.Shift)));
        zoom = CameraActions.Add("Zoom", InputActionType.Axis,
            InputBinding.Control(InputControl.Mouse(MouseAxis.Wheel)),
            InputBinding.Control(InputControl.Gesture(GestureAxis.Pinch), PinchNotchesPerDoubling));
        twist = CameraActions.Add("Twist", InputActionType.Axis,
            InputBinding.Control(InputControl.Gesture(GestureAxis.Rotate)));
        slowerTurn = Button("SlowerTurn", Keys.Divide);
        fasterTurn = Button("FasterTurn", Keys.Multiply);
        faster = Button("Faster", Keys.Add);
        slower = Button("Slower", Keys.Subtract);
        fasterDrag = Button("FasterDrag", Keys.Digit0);
        slowerDrag = Button("SlowerDrag", Keys.Digit9);
        lessSensitive = Button("LessSensitive", Keys.OemOpenBrackets);
        moreSensitive = Button("MoreSensitive", Keys.OemCloseBrackets);
        freeCamera = Button("FreeCamera", Keys.F1);
        follow = Button("Follow", Keys.F3);
        followAlt = Button("FollowAlt", Keys.F4);
        followLocked = Button("FollowLocked", Keys.F5);
        lookBack = Button("LookBack", Keys.C);
        returnBehind = CameraActions.Add("ReturnBehind", InputActionType.Button, InputBinding.Control(Key(Keys.V)),
            InputBinding.Control(InputControl.Gamepad(GamepadButton.RightThumb)));
        returnOnItsOwn = Button("ReturnOnItsOwn", Keys.B);
        wireframe = Button("Wireframe", Keys.F11);
        screenshot = Button("Screenshot", Keys.F12);
        EntityWorld.Satellites.Get<InputActions>().Add(CameraActions);
    }

    /// <summary>The camera's actions - moving, turning, following, the speed keys - to rebind or switch off together.</summary>
    public InputActionMap CameraActions { get; }

    /// <summary>Raised on the world's thread when the mouse or the keys have steered a camera of a scene - one an output
    /// looks through, not an output's own - from the press to the release, with how it stood before and after. The
    /// wheel, which has no release, ends its gesture once it has been still for a moment.</summary>
    public event EventHandler<EntityEditEventArgs> CameraSteered;

    /// <summary>Raised on the world's thread when the follow keys have hung a camera on an entity, or the free-camera key
    /// has set it free, with how it was before.</summary>
    public event EventHandler<CameraHungEventArgs> CameraHung;

    public Boolean InstrumentsEnabled { get; set; }

    public override void UnloadContent()
    {
        //audioManager.Dispose();
    }

    public override bool IsUpdateService => true;
    public override bool IsRenderingService => false;
    public override EntityServiceType ServiceType => EntityServiceType.Update;

    /// <summary>Whether the third-person keys follow the whole object or the exact entity picked. An editor turns it off
    /// and decides for itself.</summary>
    public bool FollowsWholeObject { get; set; } = true;

    /// <summary>The entity the application put the player in charge of - what the third-person keys follow when nothing
    /// is selected and the scene has none that asks for the player (<see cref="Scene.PlayerControlled"/>).</summary>
    public Entity UserControlledEntity { get; set; }

    /// <summary>
    /// The mouse turns and zooms the camera of the output under the pointer - with the middle button down, a free one is
    /// dragged across its screen plane with the pointer, as far as the plane it looks at moves - the keys and gamepad drive the camera of
    /// the output taking the keyboard - which may be another output, or none. Every visible camera is updated either way.
    /// </summary>
    public override void Update(AppTime appTime)
    {
        userControlledEntity = Selection.Current ?? observatory.KeyboardOutput?.Scene?.PlayerControlled?.Owner
            ?? UserControlledEntity;
        FollowPlayer();
        FollowSteering(appTime);

        if (observatory.PointerOutput is { Camera: { } pointerCamera } && observatory.Controls(pointerCamera))
        {
            HandlePointer(pointerCamera);
        }
        else
        {
            panning = false;
            sliding = false;
            orbiting = false;
        }

        if (observatory.KeyboardOutput is { Camera: { } keyboardCamera } keyboardOutput)
        {
            if (observatory.Controls(keyboardCamera))
            {
                HandleKeyboard(keyboardOutput, keyboardCamera, appTime);
            }

            HandleOutputKeys();
        }

        GlideZoom(appTime);
        var cameras = observatory.CurrentCameras;
        for (int i = 0; i < cameras.Count; i++)
        {
            cameras[i].Update(appTime);
            TakeOffWhenFree(cameras[i]);
        }

        UpdateIdleCameras(appTime);
    }

    // At a breakpoint: the cameras take a size given and a move the game made meanwhile - no time goes by.
    public override void UpdateAtBreakpoint()
    {
        var cameras = observatory.CurrentCameras;
        for (int i = 0; i < cameras.Count; i++)
        {
            cameras[i].Update(default);
        }

        UpdateIdleCameras(default);
    }

    // The cameras of the scenes shown that no output looks through - one traveling to its subject, say.
    private void FollowSteering(AppTime appTime)
    {
        var steered = SteeredSceneCamera();
        if (_steered != null)
        {
            if (steered == _steered)
            {
                _steeringQuietFor = 0;
                return;
            }

            _steeringQuietFor += appTime.FrameTime;
            if (steered == null && _steeringQuietFor < SteeringQuietSeconds)
            {
                return;
            }

            EndSteering();
        }

        if (steered?.Owner is { } entity)
        {
            _steered = steered;
            _steeredBefore = EditedState.Of(entity);
            _steeringQuietFor = 0;
        }
    }

    private void EndSteering()
    {
        var camera = _steered;
        _steered = null;
        if (camera.Owner is not { } entity)
        {
            return;
        }

        var after = EditedState.Of(entity);
        if (after != _steeredBefore)
        {
            CameraSteered?.Invoke(this,
                new EntityEditEventArgs(new EntityEdit([new EditedEntity(entity, _steeredBefore, after)])));
        }
    }

    private Camera SteeredSceneCamera()
    {
        if (observatory.PointerOutput is { Camera: { } pointerCamera } && observatory.Controls(pointerCamera)
            && IsSceneCamera(pointerCamera)
            && (look.IsDown || orbit.IsDown || orbitPan.IsDown || slide.IsDown || zoom.Value != 0 || twist.Value != 0
                || observatory.PointerInput is { CanLocatePointer: true } input && input.IsMouseButtonDown(MouseButton.Middle)))
        {
            return pointerCamera;
        }

        if (!_zoomGlide.IsOver && IsSceneCamera(_zoomCamera))
        {
            return _zoomCamera;
        }

        if (observatory.KeyboardOutput is { Camera: { } keyboardCamera } && observatory.Controls(keyboardCamera)
            && IsSceneCamera(keyboardCamera)
            && (move.Vector.X != 0 || move.Vector.Y != 0 || turn.Vector.X != 0 || turn.Vector.Y != 0 || roll.Value != 0
                || rise.Value != 0))
        {
            return keyboardCamera;
        }

        return null;
    }

    private bool IsSceneCamera(Camera camera)
    {
        if (camera.Owner?.Scene == null)
        {
            return false;
        }

        var outputs = observatory.Outputs;
        for (int i = 0; i < outputs.Count; i++)
        {
            if (outputs[i].OwnCamera == camera)
            {
                return false;
            }
        }

        return true;
    }

    private void UpdateIdleCameras(AppTime appTime)
    {
        foreach (var scene in observatory.ShownScenes)
        {
            var cameras = scene.Cameras;
            for (int i = 0; i < cameras.Count; i++)
            {
                if (cameras[i].GetComponent<Camera>() is { } camera && !Contains(observatory.CurrentCameras, camera))
                {
                    camera.Update(appTime);
                }
            }
        }
    }

    private static bool Contains(IReadOnlyList<Camera> cameras, Camera camera)
    {
        for (int i = 0; i < cameras.Count; i++)
        {
            if (cameras[i] == camera)
            {
                return true;
            }
        }

        return false;
    }

    // A camera free again - its travel over, its subject gone, the user's choice - comes off its subject where it stands;
    // a first-person camera rides on its host for good.
    private void TakeOffWhenFree(CameraBase camera)
    {
        var entity = camera.Owner;
        if (entity?.Owner == null || camera.Type.IsThirdPerson() || camera.Type == CameraType.FirstPerson) return;

        var scene = entity.Scene;
        entity.Transform.Position = entity.Transform.WorldPosition;
        EntityWorld.EntityManager.RemoveOwner(entity);
        EntityWorld.EntityManager.AddEntity(entity, scene);
    }

    private void HandlePointer(Camera currentCamera)
    {
        // The orbit's chord holds Alt over the look's drag, so while it is held the look gets nothing.
        Orbit(currentCamera);
        if (look.IsDown)
        {
            var pitch = look.Vector.Y * currentCamera.MouseSensitivity * LookPerPixel;
            var yaw = -look.Vector.X * currentCamera.MouseSensitivity * LookPerPixel;
            if (currentCamera.Type == CameraType.Free)
            {
                currentCamera.Look(pitch, yaw, observatory.PointerOutput?.OrbitStyle ?? CameraOrbitStyle.Turntable);
            }
            else
            {
                currentCamera.RotateRelativeXY(pitch, yaw);
            }
        }

        if (zoom.Value != 0)
        {
            StartZoom(currentCamera);
        }

        if (twist.Value != 0)
        {
            currentCamera.RotateForward(-twist.Value);
        }

        Pan(currentCamera);
    }

    // The wheel zooms toward what is under the pointer, as a canvas does - where the wheel was turned, when the host says;
    // with no pointer to go by, the middle. Its notches come out smoothly over the frames that follow; a pinch, which the
    // camera follows as the fingers go, at once.
    private void StartZoom(Camera camera)
    {
        if (camera != _zoomCamera)
        {
            _zoomGlide.Stop();
            _zoomCamera = camera;
        }

        var input = observatory.PointerInput;
        _zoomPixel = input is { CanLocatePointer: true } ? input.WheelPosition ?? input.RelativePosition : null;
        FindZoomPoint();
        if (input is { MouseWheelDelta: not 0 })
        {
            _zoomGlide.Add(zoom.Value);
        }
        else
        {
            Zoom(zoom.Value);
        }
    }

    private void FindZoomPoint()
    {
        _zoomedTo = _zoomCamera.WorldPosition;
        _zoomPoint = _zoomPixel is { } pixel && ZoomsToDepth(_zoomCamera) ? PointBeside(_zoomCamera, pixel) : null;
    }

    // What is under the pixel; over nothing, a place as far off as what is nearest it toward the middle of the view - the
    // sky beside a planet is zoomed to as the planet is.
    private WorldPosition? PointBeside(Camera camera, Vector2F pixel)
    {
        var middle = new Vector2F(camera.Width / 2f, camera.Height / 2f);
        for (var step = 0; step <= StepsToMiddle; step++)
        {
            if (!HitUnder(camera, pixel + (middle - pixel) * (step / (float)StepsToMiddle), out var fromCamera))
            {
                continue;
            }

            if (step == 0)
            {
                return camera.WorldPosition + fromCamera;
            }

            var direction = PickRay.FromCamera(camera, pixel).Ray.Direction.As<double>();
            var ahead = Vector3<double>.Dot(direction, camera.Forward);
            return ahead > 1e-6
                ? camera.WorldPosition + direction * (Vector3<double>.Dot(fromCamera.As<double>(), camera.Forward) / ahead)
                : null;
        }

        return null;
    }

    // How far the wheel reaches over nothing: to the nearest surface told of - a step in space a share of the way to the
    // nearest world, not of where the camera last looked - else the focus distance.
    private static double DepthOverNothing(Camera camera) =>
        double.IsFinite(camera.SurfaceDistance) ? camera.SurfaceDistance : camera.FocusDistance;

    private static double SpeedOf(Camera camera) =>
        ZoomsToDepth(camera) && double.IsFinite(camera.SurfaceDistance)
            ? Math.Max(camera.Velocity, Math.Min(camera.SurfaceDistance, camera.SightDistance) / SecondsToSurface)
            : camera.Velocity;

    private static bool ZoomsToDepth(Camera camera) =>
        camera.Type == CameraType.Free && camera.ProjectionType != CameraProjectionType.Ortho;

    private void GlideZoom(AppTime appTime)
    {
        if (_zoomGlide.IsOver)
        {
            return;
        }

        if (_zoomCamera.Owner == null || !observatory.Controls(_zoomCamera) || !Contains(observatory.CurrentCameras, _zoomCamera))
        {
            _zoomGlide.Stop();
            return;
        }

        // Moved otherwise meanwhile - flown, sent elsewhere - it has something else under the pointer.
        if (_zoomCamera.WorldPosition != _zoomedTo)
        {
            FindZoomPoint();
        }

        Zoom(_zoomGlide.Advance(Math.Min(appTime.FrameTime, LongestGlideFrame), _zoomCamera.ZoomTime / 1000.0));
        _frames?.Watch();
    }

    private void Zoom(double notches)
    {
        if (_zoomPixel is { } pixel)
        {
            var depth = _zoomPoint is { } point
                ? Vector3<double>.Dot(point - _zoomCamera.WorldPosition, _zoomCamera.Forward)
                : DepthOverNothing(_zoomCamera);
            _zoomCamera.ZoomAt(notches, pixel, depth);
        }
        else
        {
            _zoomCamera.Zoom(notches);
        }

        _zoomedTo = _zoomCamera.WorldPosition;
    }

    // Shift with two fingers slides the camera as the middle button drags it: what was under the pointer when a stroke of
    // the fingers began stays under them - each stroke takes its own, the pointer may have moved between them. Whether it
    // slid.
    private bool Slide(Camera camera)
    {
        if (!slide.IsDown)
        {
            sliding = false;
            return false;
        }

        panning = false;
        if (!sliding || camera != slideCamera)
        {
            var at = observatory.PointerInput is { CanLocatePointer: true } input
                ? input.RelativePosition
                : new Vector2F(camera.Width / 2, camera.Height / 2);
            slideDepth = DepthUnder(camera, at);
            slideCamera = camera;
            sliding = true;
        }

        var unitsPerPixel = ScreenSpace.UnitsPerPixel(camera, camera.WorldPosition + camera.Forward * slideDepth);
        camera.TranslateRight(-slide.Vector.X * unitsPerPixel);
        camera.TranslateUp(-slide.Vector.Y * unitsPerPixel);
        return true;
    }

    private void Pan(Camera camera)
    {
        if (Slide(camera))
        {
            return;
        }

        if (observatory.PointerInput is not { CanLocatePointer: true } input || !input.IsMouseButtonDown(MouseButton.Middle))
        {
            panning = false;
            return;
        }

        var at = input.RelativePosition;
        if (panning && camera == panCamera)
        {
            var moved = at - panFrom;
            var grabbed = camera.WorldPosition + camera.Forward * panDepth;
            var unitsPerPixel = ScreenSpace.UnitsPerPixel(camera, grabbed);
            camera.TranslateRight(-moved.X * unitsPerPixel);
            camera.TranslateUp(-moved.Y * unitsPerPixel);
        }
        else
        {
            panDepth = DepthUnder(camera, at);
        }

        panFrom = at;
        panCamera = camera;
        panning = true;
    }

    // Alt with the right button turns a free camera about a point: what was under the pointer when the chord went down,
    // before the drag moved, or the middle of the view where nothing was - out in space, say. The point stays until the
    // chord is let go. A camera that cannot orbit - on a host, following - turns about itself, as the look would.
    // A pan of fingers with Alt does the same about what is under the pointer, which it does not move: the point stays
    // until Alt is let go, the pointer is moved or the camera is flown, as one pan ending and the next beginning is not
    // told here.
    private void Orbit(Camera camera)
    {
        var byPan = !orbit.IsHeld && orbitPan.IsHeld;
        if (!orbit.IsHeld && !byPan || observatory.PointerInput is not { CanLocatePointer: true } input)
        {
            orbiting = false;
            return;
        }

        var action = byPan ? orbitPan : orbit;
        if (byPan && !action.IsDown)
        {
            // Alt outlasts the drag's button: the drag is over, and the next one takes a point of its own.
            orbiting &= orbitingByPan;
            return;
        }

        var pitch = action.Vector.Y * camera.MouseSensitivity * LookPerPixel;
        var yaw = -action.Vector.X * camera.MouseSensitivity * LookPerPixel;
        if (!camera.CanOrbit)
        {
            orbiting = false;
            if (action.IsDown)
            {
                camera.RotateRelativeXY(pitch, yaw);
            }

            return;
        }

        var at = input.RelativePosition;
        if (!orbiting || camera != orbitCamera || byPan != orbitingByPan ||
            byPan && (at != orbitedFrom || camera.WorldPosition != orbitedTo || HasTurned(camera.Rotation, orbitedRotation)))
        {
            camera.OrbitPivot = PointUnder(camera, at);
            orbitCamera = camera;
            orbitedFrom = at;
            orbitingByPan = byPan;
            orbiting = true;
        }

        if (action.IsDown)
        {
            var about = camera.OrbitPivot ?? PointUnder(camera, at);
            camera.Orbit(about, pitch, yaw, observatory.PointerOutput?.OrbitStyle ?? CameraOrbitStyle.Turntable);
            orbitedTo = camera.WorldPosition;
            orbitedRotation = camera.Rotation;
        }
    }

    // More than what a rotation wears off as it is normalized.
    private static bool HasTurned(QuaternionF rotation, QuaternionF from) =>
        1 - MathF.Abs(QuaternionF.Dot(rotation, from)) > 1e-6f;

    private double DepthUnder(Camera camera, Vector2F pixel) =>
        HitUnder(camera, pixel, out var fromCamera)
            ? Vector3F.Dot(fromCamera, camera.Forward.As<float>())
            : camera.FocusDistance;

    // The point of the scene under the pixel, in the world; the middle of the view where nothing is.
    private WorldPosition PointUnder(Camera camera, Vector2F pixel) =>
        HitUnder(camera, pixel, out var fromCamera)
            ? camera.WorldPosition + fromCamera
            : camera.WorldPosition + camera.Forward * camera.FocusDistance;

    // Whether a mesh of the scene shown is under the pixel, ahead of the camera's near plane; where, from the camera.
    private bool HitUnder(Camera camera, Vector2F pixel, out Vector3F fromCamera)
    {
        var roots = (observatory.PointerScene ?? EntityWorld.MainScene).RootEntities;
        var ray = PickRay.FromCamera(camera, pixel);
        var hit = Picking.Pick(roots, ray, PickMode.Triangles);
        fromCamera = hit.Point;
        var ahead = hit.IsHit && Vector3F.Dot(hit.Point, camera.Forward.As<float>()) > camera.ZNear;
        var sight = (float)camera.SightDistance;
        var direction = ray.Ray.Direction;
        if (float.IsFinite(sight) && sight > camera.ZNear && (!ahead || Vector3F.Dot(hit.Point, direction) > sight))
        {
            fromCamera = ray.Ray.Position + direction * (sight - Vector3F.Dot(ray.Ray.Position, direction));
            return true;
        }

        return ahead;
    }

    private void HandleKeyboard(UniverseOutput output, Camera currentCamera, AppTime appTime)
    {
        Double cameraMovementSpeed = SpeedOf(currentCamera) * appTime.FrameTime;
        float rotationAngle = currentCamera.RotationSpeed * (float)appTime.FrameTime;

        if (slowerTurn.IsPressed)
        {
            currentCamera.RotationSpeed -= 1f;
        }

        if (fasterTurn.IsPressed)
        {
            currentCamera.RotationSpeed += 1f;
        }

        if (faster.IsPressed)
        {
            currentCamera.Velocity *= 2;
        }

        if (slower.IsPressed)
        {
            currentCamera.Velocity /= 2;
        }

        if (fasterDrag.IsPressed)
        {
            currentCamera.DragVelocity *= 2;
        }

        if (slowerDrag.IsPressed)
        {
            currentCamera.DragVelocity /= 2;
        }

        if (lessSensitive.IsPressed)
        {
            currentCamera.MouseSensitivity -= 0.1f;
        }

        if (moreSensitive.IsPressed)
        {
            currentCamera.MouseSensitivity += 0.1f;
        }

        if (currentCamera.Type == CameraType.Free)
        {
            if (turn.Vector.X != 0 || turn.Vector.Y != 0)
            {
                currentCamera.Look(-rotationAngle * turn.Vector.Y, -rotationAngle * turn.Vector.X, output.OrbitStyle);
            }
        }
        else
        {
            if (turn.Vector.X != 0)
            {
                currentCamera.RotateUp(-rotationAngle * turn.Vector.X);
            }

            if (turn.Vector.Y != 0)
            {
                currentCamera.RotateRight(-rotationAngle * turn.Vector.Y);
            }
        }

        if (roll.Value != 0)
        {
            currentCamera.RotateForward(rotationAngle * roll.Value);
        }

        if (move.Vector.Y != 0)
        {
            if (currentCamera.Type.IsThirdPerson())
            {
                currentCamera.Zoom(move.Vector.Y * ZoomNotchesPerMeter * cameraMovementSpeed);
            }
            else
            {
                currentCamera.TranslateForward(move.Vector.Y * cameraMovementSpeed);
            }
        }

        if (move.Vector.X != 0)
        {
            currentCamera.TranslateRight(move.Vector.X * cameraMovementSpeed);
        }

        if (rise.Value != 0)
        {
            currentCamera.TranslateUp(rise.Value * cameraMovementSpeed);
        }

        var typeBefore = currentCamera.Type;
        var hostBefore = currentCamera.Owner?.Owner;
        var stateBefore = currentCamera.Owner is { } cameraEntity ? EditedState.Of(cameraEntity) : default;
        if (freeCamera.IsPressed)
        {
            if (currentCamera.Type != CameraType.Free)
            {
                currentCamera.SetFreeCamera();
            }
        }

        if (follow.IsPressed)
        {
            if (Selection.Current?.GetComponent<Camera>() is { } selectedCamera)
            {
                output.Camera = selectedCamera;
                Selection.Current = null;
            }
            else
            {
                Follow(currentCamera, userControlledEntity, Vector3F.Zero, CameraType.ThirdPersonFree);
            }
        }

        if (followAlt.IsPressed)
        {
            Follow(currentCamera, userControlledEntity, new Vector3F(-10, 0, 0), CameraType.ThirdPersonFreeAlt);
        }

        if (followLocked.IsPressed)
        {
            Follow(currentCamera, userControlledEntity, new Vector3F(-10, 0, 0), CameraType.ThirdPersonLocked);
        }

        var hostAfter = currentCamera.Owner?.Owner;
        if (currentCamera.Owner is { } hung && (currentCamera.Type != typeBefore || hostAfter != hostBefore))
        {
            CameraHung?.Invoke(this,
                new CameraHungEventArgs(hung, typeBefore, hostBefore, stateBefore, currentCamera.Type, hostAfter));
        }

        if (lookBack.IsPressed)
        {
            if ((currentCamera.Type == CameraType.ThirdPersonFree) ||
                (currentCamera.Type == CameraType.ThirdPersonFreeAlt))
            {
                currentCamera.SetThirdPersonLookBackwards(true);
            }
        }

        if (lookBack.IsReleased)
        {
            if ((currentCamera.Type == CameraType.ThirdPersonFree) ||
                (currentCamera.Type == CameraType.ThirdPersonFreeAlt))
            {
                currentCamera.SetThirdPersonLookBackwards(false);
            }
        }

        // A camera locked behind its subject: back behind it now, and swinging back on its own or staying where turned.
        if (returnBehind.IsPressed)
        {
            currentCamera.ReturnBehind();
        }

        if (returnOnItsOwn.IsPressed)
        {
            currentCamera.ReturnsOnItsOwn = !currentCamera.ReturnsOnItsOwn;
        }

    }

    // Keys that do not move the camera, so they work whatever camera the output shows.
    private void HandleOutputKeys()
    {
        if (wireframe.IsPressed)
        {
            Selection.Current?.SetWireFrame();
        }

        if (screenshot.IsPressed)
        {
            foreach (var window in observatory.Outputs)
            {
                var filename = $"Screenshot_{window.Name}" + DateTime.Now.ToString("dd_MM_yyyy hh_mm_ss_ffff", CultureInfo.InvariantCulture) + ".jpg";
                window?.TakeScreenshotAsync(filename, ImageFileType.Png);
            }
        }
    }

    private InputAction Button(string name, Keys key)
    {
        return CameraActions.Add(name, InputActionType.Button, InputBinding.Control(Key(key)));
    }

    private static InputControl Key(Keys key)
    {
        return InputControl.Key(key);
    }

    private static InputControl Pad(GamepadAxis axis)
    {
        return InputControl.Gamepad(axis);
    }

    private void Follow(Camera camera, Entity subject, Vector3F relativeRotation, CameraType type)
    {
        if (subject == null)
        {
            return;
        }

        if (FollowsWholeObject)
        {
            subject = RootOf(subject);
        }

        if (camera.Type == type && camera.Subject == subject)
        {
            return;
        }

        EntityWorld.EntityManager.SetOwner(camera.Owner, subject);
        camera.SetThirdPersonCamera(subject, relativeRotation, type);
    }

    // In a game, the cameras behind what the player was in charge of go behind what they are in charge of now.
    private void FollowPlayer()
    {
        foreach (var scene in observatory.ShownScenes)
        {
            if (!scene.IsPlayed || scene.PlayerControlled is not { } now)
            {
                continue;
            }

            if (_inCharge.TryGetValue(scene, out var before) && before != now)
            {
                foreach (var output in observatory.OutputsOf(scene))
                {
                    if (output.Camera is { } camera && camera.Type.IsThirdPerson()
                        && IsBehind(camera, before.Owner, now.Owner))
                    {
                        Follow(camera, now.Owner, new Vector3F(-10, 0, 0), camera.Type);
                    }
                }
            }

            _inCharge[scene] = now;
        }

        foreach (var scene in _inCharge.Keys)
        {
            if (scene.IsRemoved || !scene.IsPlayed)
            {
                _inCharge.Remove(scene);
            }
        }
    }

    // Whether it is hung on entity, a part of it or what holds it - and not other as well.
    private static bool IsBehind(CameraBase camera, Entity entity, Entity other) => camera.Subject is { } subject &&
        (IsUnder(subject, entity) || IsUnder(entity, subject) && !IsUnder(other, subject));

    private static Entity RootOf(Entity entity)
    {
        var root = entity;
        while (root.Owner != null)
        {
            root = root.Owner;
        }

        return root;
    }

    private void EntityManagerEntityRemoved(object sender, EntityEventArgs e)
    {
        var outputs = observatory.Outputs;
        for (int i = 0; i < outputs.Count; i++)
        {
            var cameras = outputs[i].Cameras;
            for (int j = 0; j < cameras.Count; j++)
            {
                if (IsUnder(cameras[j].Owner, e.Entity))
                {
                    cameras[j].Type = CameraType.Free;
                }
            }
        }

        if (IsUnder(UserControlledEntity, e.Entity))
        {
            UserControlledEntity = null;
        }
    }

    private static bool IsUnder(Entity entity, Entity ancestor)
    {
        for (var current = entity; current != null; current = current.Owner)
        {
            if (current == ancestor)
            {
                return true;
            }
        }

        return false;
    }
}
