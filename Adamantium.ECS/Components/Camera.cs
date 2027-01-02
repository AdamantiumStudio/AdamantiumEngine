using System;
using Adamantium.Core;
using Adamantium.ECS.Components.Extensions;
using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;
using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.ECS.Components
{
    /// <summary>
    /// Component represents camera
    /// </summary>
    [ViewModel]
    public partial class Camera : CameraBase
    {
        // Clip depth turned back from reversed - the near plane at 1 - to the 0-to-1 a frustum is taken from: z becomes
        // w - z, so the same volume with its near and far planes where a frustum looks for them.
        private static readonly Matrix4x4F StandardDepth = new(1, 0, 0, 0, 0, 1, 0, 0, 0, 0, -1, 0, 0, 0, 1, 1);

        private QuaternionF rotationToSync;
        private int rotationTime;
        private bool rotationDone = true;
        private double rotationDuration;
        private QuaternionF startingRotation;
        private int moveTime;
        private bool moveToObjectDone = true;
        private double moveToDuration = 0;
        private WorldPosition startingOffset;
        private WorldPosition endingPosition;
        // What a jump flies to: its distance from it shrinks by the same share each moment; null for a plain move.
        private WorldPosition? flightTarget;
        private double paceTold = 1;
        private double pace = 1;
        private double heldBack;
        private const double MostHeldBackMilliseconds = 3000;
        private const double PaceRiseSeconds = 0.1;
        private QuaternionF flightTurnFrom;
        private QuaternionF flightTurnTo;
        private WorldPosition? center;
        private double centerDistance;
        // The nearest surface told of since the last update; infinite while none was.
        private double surfaceTold = double.PositiveInfinity;

        // The highest ground told since the last update, and the ground it stands over this one: that and Ground's.
        private WorldPosition? groundTold;
        private const double PlacePrecision = 1.0 / (1L << 49);

        // An orbit is turned in float: the same place round a subject comes out this share of its radius apart. Of a
        // huge one that is meters, which are a move: a millimeter at most is taken for the same place.
        private const double OrbitPrecision = 1.0 / (1L << 21);
        private const double MaxOrbitRounding = 0.001;

        // As near its subject's turn as this, a steadied one is there: a small share of a pixel, and catching up by a
        // share of what is left stops short of it in float.
        private const float SettledTurn = 1e-5f;
        private WorldPosition? standingGround;
        private WorldPosition? flownTo;
        private WorldPosition liftedTo;
        private double sightTold = double.PositiveInfinity;
        private double _sight = double.PositiveInfinity;
        private SightUnder? _sightUnder;
        private SightUnder? _sightUnderTold;

        // How far a jump stands from an object with no bounds to frame: an empty entity, a group.
        private const double UnframedDistance = 5;

        private const double FocusFloor = 1;

        // How deep what is drawn on the screen reaches with no far plane.
        private const float UiDepthReach = 1_000_000f;
        private const float SmallestOrthoScale = 1e-6f;
        private const float LargestOrthoScale = 1e6f;

        private void ScaleOrtho(double factor)
        {
            var scaled = OrthoScale * (float)factor;
            if (scaled.X is >= SmallestOrthoScale and <= LargestOrthoScale && scaled.Y is >= SmallestOrthoScale and <= LargestOrthoScale)
            {
                OrthoScale = scaled;
            }
        }

        private static readonly float IsometricAxis = 1 / MathF.Sqrt(3);

        private CameraProjectionType shownProjection;
        private bool projectionShown;
        private bool blending;
        private bool turning;
        private bool _leveling;
        private double _levelElapsed;
        private float _leveledLean;
        private bool _waitedForTurn;
        private Matrix4x4F blendFrom;
        private Matrix4x4F blendedProjection;
        private double changeElapsed;
        private double changeTime;
        private QuaternionF turnFrom;
        private QuaternionF turnTo;
        private WorldPosition turnPivot;
        private double turnDistance;
        private double turnElapsed;
        private double turnTime;
        private bool isometricShown;
        private bool isometricTurned;
        private QuaternionF rotationBeforeIsometric;
        private QuaternionF isometricRotation;
        private Entity shownSubject;
        private bool subjectShown;
        private bool traveling;
        // Where the orbit last put the camera, in its host's space: moved off it by anything else - the editor's move tool,
        // say - the orbit is taken from where it stands now.
        private WorldPosition? placedInOrbit;

        // What an orbit follows, steadied: the subject's turn lagging behind its own, and how far its middle stands from
        // where it was along its up - so a body rocking on its springs does not shake the view. Lost with the subject.
        private QuaternionF? steadyTurn;
        private double steadyLift;
        private WorldPosition? steadyCenter;
        private Entity steadySubject;

        /// <summary>
        /// How long, in seconds, a camera orbiting its subject takes to catch up with the subject's turn - the one locked
        /// behind it - and with its rise and fall along its own up: a car rocking and bouncing on its springs leaves the
        /// view still, while it follows the car round a corner. 0 holds the camera fast to its subject. A
        /// frame with no time, or a subject changed, catches it up at once.
        /// </summary>
        public float Steadiness { get; set; } = 0.35f;

        /// <summary>
        /// How long, in seconds, a camera locked behind its subject and turned round it by hand is left where it was
        /// turned while its subject goes along in a game, before it swings back behind: as a driving game's camera does.
        /// Standing, it is left where it was turned however long; 0 leaves it there going too. In the editor it stays
        /// where it is turned, whatever this is.
        /// </summary>
        public float ReturnDelay { get; set; } = 1.5f;

        /// <summary>How fast, in meters a second, its subject goes along for it to swing back on its own.</summary>
        public float ReturnSpeed { get; set; } = 1f;

        /// <summary>How long, in seconds, it takes to swing back behind its subject once <see cref="ReturnDelay"/> is
        /// up: about two thirds of the way in this time, the rest more slowly.</summary>
        public float ReturnTime { get; set; } = 0.5f;

        /// <summary>Whether a camera locked behind its subject swings back behind on its own once it has gone along
        /// <see cref="ReturnDelay"/>; off, it stays where it was turned - to watch from the side - until
        /// <see cref="ReturnBehind"/> brings it back.</summary>
        public bool ReturnsOnItsOwn { get; set; } = true;

        [Bindable]
        public partial bool IsGameCamera { get; set; }

        partial void OnIsGameCameraChanged(bool value)
        {
            if (value && Owner?.Scene is { } scene)
            {
                scene.GameCamera = this;
            }
        }

        // Where in its orbit it stood behind its subject before it was turned by hand in the game, and how long since;
        // and whether it was told to swing back now.
        private QuaternionF? restOrbit;
        private double leftAlone;
        // Where its subject stood the frame before, to tell how fast it goes.
        private WorldPosition? subjectWas;
        private bool returning;
        private double travelElapsed;
        private WorldPosition travelFrom;
        private QuaternionF travelViewFrom;
        private WorldPosition lastStanding;
        private bool entityTurnKnown;
        private Quaternion<double> knownEntityTurn;
        private QuaternionF lastView = QuaternionF.Identity;
        private bool initialized;
        private static readonly Vector3F WorldUp = -Vector3F.UnitY;
        private Vector3F? _zenith;
        private Vector3F _vertical = WorldUp;
        private QuaternionF _verticalFor = QuaternionF.Identity;

        public Camera()
        {
        }

        /// <summary>
        /// Initializes camera instance from field of view , window width, window height, near and far planes
        /// </summary>
        /// <param name="fov">Field of view</param>
        /// <param name="width">Window width</param>
        /// <param name="height">Window height</param>
        /// <param name="znear">Distance to near plane</param>
        /// <param name="zfar">Distance to far plane</param>
        public Camera(Single fov, UInt32 width, UInt32 height, Single znear, Single zfar)
        {
            Rotation = QuaternionF.Identity;

            LookDirection = Vector3<double>.ForwardLH;
            Up = -Vector3<double>.UnitY;
            Velocity = 1;
            CurrentVelocity = 0;
            DragVelocity = 200;
            Width = width;
            Height = height;

            Fov = fov;
            AspectRatio = (float)width / height;
            ZNear = znear;
            ZFar = zfar;

            RotationSpeed = 35f;
            MouseSensitivity = 0.8f;
            Type = CameraType.Free;

            IsLookingBackwards = false;

            Initialize();
        }

        /// <summary>
        /// Initializes camera instance from position, lookAt vector, Up vector, field of view , window width, window height, near and far planes
        /// </summary>
        /// <param name="lookAt">Look at vector defining forward direction</param>
        /// <param name="up">Up vector defining initial up direction</param>
        /// <param name="fov">Field of view</param>
        /// <param name="width">Window width</param>
        /// <param name="height">Window height</param>
        /// <param name="znear">Distance to near plane</param>
        /// <param name="zfar">Distance to far plane</param>
        public Camera(Vector3<double> lookAt, Vector3<double> up, Single fov, UInt32 width, UInt32 height,
           Single znear, Single zfar)
        {
            Rotation = QuaternionF.Identity;
            LookDirection = lookAt;
            Up = up;
            Velocity = 1;
            CurrentVelocity = 0;
            DragVelocity = 200;
            Width = width;
            Height = height;

            Fov = fov;
            AspectRatio = (float)width / height;
            ZNear = znear;
            ZFar = zfar;

            RotationSpeed = 35f;
            MouseSensitivity = 5.0f;
            Type = CameraType.Free;

            IsLookingBackwards = false;
            Initialize();
        }

        public Vector3F? Zenith
        {
            get => _zenith;
            set
            {
                if (value is not { } up)
                {
                    if (_zenith is { } left && !IsRolledOver(left))
                        SetVertical(left);

                    _zenith = null;
                    return;
                }

                var length = up.Length();
                if (!float.IsFinite(length) || length < 1e-6f)
                    throw new ArgumentException("A zenith is a direction.", nameof(value));

                _zenith = up / length;
            }
        }

        /// <summary>The lowest the camera may stand, a point in the world under it - the ground there and a little over -
        /// below which, along its <see cref="Zenith"/>, a camera standing on its own never goes: moved into it or found
        /// in it, it is lifted straight up onto it, so it slides along the ground. None, and nothing holds it up.</summary>
        public WorldPosition? Ground { get; set; }

        /// <summary>The point an orbit under way goes about; it goes along when the camera is carried.</summary>
        public WorldPosition? OrbitPivot { get; set; }

        /// <summary>How far, in meters, a camera is held over a ground told it (<see cref="TellGround"/>): clear of its
        /// near plane.</summary>
        public const double GroundClearance = 0.3;

        /// <summary>Tells the camera the ground's surface stands at <paramref name="point"/> under it this frame - the
        /// game's physics does, from the colliders below it, and a module from a ground of its own, such as soft soil; the
        /// highest told, <see cref="GroundClearance"/> over, or <see cref="Ground"/> if higher, holds the camera up as it
        /// updates, one orbiting its subject too.</summary>
        public void TellGround(WorldPosition point)
        {
            point += Upward.As<double>() * GroundClearance;
            if (groundTold is not { } told || Vector3<double>.Dot(point - told, Upward.As<double>()) > 0)
            {
                groundTold = point;
            }
        }

        /// <summary>Up for the ground: the camera's <see cref="Zenith"/>, the world's up while it has none.</summary>
        internal Vector3F Upward => _zenith ?? WorldUp;

        /// <summary>How far, in meters, the nearest surface the world's modules told of (<see cref="TellSurface"/>) in the
        /// last frame stands from the camera - a planet's ground, a star's; infinite while none was. The wheel over nothing
        /// and the movement keys go by it, so the camera crosses space as it crosses a room.</summary>
        public double SurfaceDistance { get; private set; } = double.PositiveInfinity;

        /// <summary>Tells the camera a surface stands <paramref name="distance"/> meters from it this frame - none below 0;
        /// the nearest told becomes <see cref="SurfaceDistance"/> as the camera updates.</summary>
        public void TellSurface(double distance)
        {
            if (distance < surfaceTold)
            {
                surfaceTold = Math.Max(distance, 0);
            }
        }

        public double SightDistance => _sightUnder is { } under && under.HeightOf(WorldPosition) < 0
            ? Math.Min(_sight, under.Distance)
            : _sight;

        /// <summary>Slows a flight to <paramref name="share"/> of its pace this frame, a few seconds in all.</summary>
        public void TellPace(double share)
        {
            paceTold = Math.Min(paceTold, Math.Clamp(share, 0, 1));
        }

        /// <summary>Tells the camera it sees no farther than <paramref name="distance"/> meters this frame.</summary>
        public void TellSight(double distance)
        {
            if (distance < sightTold)
            {
                sightTold = Math.Max(distance, 0);
            }
        }

        /// <summary>Tells the camera that under <paramref name="level"/> it sees no farther than <paramref name="distance"/> meters.</summary>
        public void TellSightUnder(WorldPosition level, Vector3<double> up, double distance)
        {
            var told = new SightUnder(level, up, Math.Max(distance, 0));
            var height = Math.Max(told.HeightOf(WorldPosition), 0);
            // Several waters about: one the camera is under, or else the one it is the least over, it may go under before
            // it is told again.
            if (double.IsFinite(height) && double.IsFinite(distance)
                && (_sightUnderTold is not { } nearest || height < Math.Max(nearest.HeightOf(WorldPosition), 0)))
            {
                _sightUnderTold = told;
            }
        }

        // Down for the horizon: what the view's axes are leveled against.
        private Vector3F Down => -(_zenith ?? WorldUp);

        private void LiftOverGround()
        {
            if (standingGround is not { } ground || Owner == null || RidesOnSubject)
                return;

            if (flownTo is { } wanted && moveToObjectDone)
            {
                SettleWhereFlown(wanted, ground);
                return;
            }

            // Moved into the ground, or the ground risen over it: lifted straight up onto it - the move along the ground is
            // preserved, so the camera slides along it and climbs it.
            var up = (_zenith ?? WorldUp).As<double>();
            var position = Standing;
            var over = Vector3<double>.Dot(position - ground, up);
            if (over < 0)
                Standing = position - up * over;
        }

        private void SettleWhereFlown(WorldPosition wanted, WorldPosition ground)
        {
            if ((Standing - liftedTo).LengthSquared() > 1e-6)
            {
                flownTo = null;
                return;
            }

            if (LookAtObject is { } subject && flightTarget is { } aimed
                && MeasureInWorld(subject, out var now, out _))
            {
                wanted += now - aimed;
                flownTo = wanted;
                flightTarget = now;
            }

            var up = (_zenith ?? WorldUp).As<double>();
            var over = Vector3<double>.Dot(wanted - ground, up);
            Standing = over < 0 ? wanted - up * over : wanted;
            liftedTo = Standing;
        }

        /// <summary>
        /// Initialize view/projection matrices for camera
        /// </summary>
        public sealed override void Initialize()
        {
            GetAxisFromViewMatrix();
            BuildPerspectiveFoV();
            BuildOrthoProjection();
            BuildUiProjection();
            ProjectionStale = false;
            Frustum = new BoundingFrustum<float>(ViewMatrix * ProjectionMatrix * StandardDepth);
            initialized = true;
            base.Initialize();
        }

        /// <summary>
        /// Updates camera`s frustum
        /// </summary>
        public void UpdateFrustum()
        {
            Frustum = new BoundingFrustum<float>(ViewMatrix * ProjectionMatrix * StandardDepth);
        }

        private Matrix4x4F _viewProjectionMatrix;

        public Matrix4x4F ViewProjectionMatrix => _viewProjectionMatrix;

        /// <summary>How far the picture is shifted over the target, in clip space: a part of a pixel, another in each
        /// frame, for frames to be gathered into a smooth one. Zero except while such a frame is drawn; what is seen
        /// and picked is told without it (<see cref="CameraBase.Frustum"/>).</summary>
        public Vector2F ClipShift
        {
            get => clipShift;
            set
            {
                if (clipShift == value)
                {
                    return;
                }

                clipShift = value;
                _viewProjectionMatrix = ViewMatrix * ProjectionMatrix;
            }
        }

        private Vector2F clipShift;

        private Matrix4x4F Shifted(Matrix4x4F projection)
        {
            projection.M11 += clipShift.X * projection.M14;
            projection.M12 += clipShift.Y * projection.M14;
            projection.M21 += clipShift.X * projection.M24;
            projection.M22 += clipShift.Y * projection.M24;
            projection.M31 += clipShift.X * projection.M34;
            projection.M32 += clipShift.Y * projection.M34;
            projection.M41 += clipShift.X * projection.M44;
            projection.M42 += clipShift.Y * projection.M44;
            return projection;
        }

        ///<summary>
        ///Decides which algorithm will be used for building the field of view.
        ///</summary>
        ///<remarks>
        ///Uses Camera Component as input.
        ///</remarks>
        public void BuildPerspectiveFoV()
        {
            // Reversed depth: the near plane at 1 and the far at 0, as the planes given swapped make it - a float depth's
            // precision then even out to the far plane, where standard depth leaves almost none.
            if (Width > Height)
            {
                BuildPerspectiveFovX(ZFar, ZNear);
            }
            else
            {
                BuildPerspectiveFovY(ZFar, ZNear);
            }

            // No far plane - a planet across, a star beyond it: the far plane taken to infinity, where reversed depth
            // lands it on nought, so nothing is cut however far, and depth is the near plane over the distance.
            if (float.IsPositiveInfinity(ZFar))
            {
                var projection = PerspectiveProjection;
                projection.M33 = 0;
                projection.M43 = ZNear;
                PerspectiveProjection = projection;
            }
        }

        private void BuildOrthoProjection()
        {
            var far = Math.Max(OrthoFar, OrthoNear + 1);
            // Reversed depth, as the perspective's.
            OrthoProjection = Matrix4x4.CreateOrthoLH<float>(Width, Height, far, OrthoNear) * Matrix4x4.CreateScale<float>(OrthoScale.X, OrthoScale.Y, 1);
        }

        /// <summary>The projection drawn now: while <see cref="CameraBase.ProjectionType"/> changes, one flowing from the
        /// old into the new.</summary>
        public override Matrix4x4F ProjectionMatrix =>
            Shifted(blending ? blendedProjection : ProjectionOf(projectionShown ? shownProjection : ProjectionType));

        private void FollowProjection(AppTime appTime)
        {
            var wanted = ProjectionType;
            var isometric = IsIsometric;
            if (isometricTurned && !turning && Math.Abs(QuaternionF.Dot(Rotation, isometricRotation)) < 0.9999f)
            {
                isometricTurned = false;
                isometricShown = false;
                IsIsometric = isometric = false;
            }

            if (!projectionShown)
            {
                shownProjection = wanted;
                isometricShown = false;
                projectionShown = true;
            }
            else if (wanted != shownProjection)
            {
                StartProjectionChange(shownProjection, wanted);
                shownProjection = wanted;
            }

            if (isometric != isometricShown || (isometric && !isometricTurned && !turning && TurnsToIsometric()))
            {
                StartIsometricTurn(isometric);
                isometricShown = isometric;
            }

            var step = appTime.FrameTime * 1000;
            if (blending)
            {
                changeElapsed += step;
                var done = Done(changeElapsed, changeTime);
                blendedProjection = Matrix4x4F.Lerp(blendFrom, BlendableProjection(wanted), Eased(done));
                blending = done < 1;
            }

            if (turning)
            {
                turnElapsed += step;
                var done = Done(turnElapsed, turnTime);
                TurnAbout(QuaternionF.Slerp(turnFrom, turnTo, Eased(done)));
                turning = done < 1;
            }
        }

        private static double Done(double elapsed, double time) => time > 0 ? Math.Min(elapsed / time, 1) : 1;

        private static float Eased(double done) => (float)(done * done * (3 - 2 * done));

        /// <summary>Where it stands and how it looks now, for another camera to show (<see cref="ShowFrom"/>).</summary>
        public CameraView TakeView() => new()
        {
            Position = Owner.Transform.Position.ToVector(),
            Rotation = Rotation,
            Projection = ProjectionType,
            IsIsometric = IsIsometric,
            FocusDistance = FocusDistance,
            OrthoScale = ProjectionType == CameraProjectionType.Perspective ? Vector2F.Zero : OrthoScale
        };

        /// <summary>Stands where <paramref name="view"/> stood and looks as it did, at once - as a camera put back.</summary>
        public void ShowFrom(CameraView view)
        {
            Owner.Transform.Position = new WorldPosition(view.Position);
            Rotation = view.Rotation;
            // The focus first: a flat view with no scale given is sized from it.
            if (view.FocusDistance > 0)
            {
                FocusDistance = view.FocusDistance;
            }

            ShowProjectionAtOnce(view.Projection, view.OrthoScale);
            IsIsometric = view.IsIsometric;
            Owner.NotifyUpdated();
        }

        /// <summary>
        /// Shows <paramref name="type"/> from the next frame with no flowing into it, as a camera put back as it was: a
        /// flat one at <paramref name="orthoScale"/>, not sized from the focus as a change of projection sizes it; at the
        /// focus's size when no scale is given (zero).
        /// </summary>
        public void ShowProjectionAtOnce(CameraProjectionType type, Vector2F orthoScale)
        {
            ProjectionType = type;
            if (type != CameraProjectionType.Perspective)
            {
                OrthoScale = orthoScale.X > 0 && orthoScale.Y > 0 ? orthoScale : OrthoScaleAt(FocusDepth());
            }

            shownProjection = type;
            projectionShown = true;
            blending = false;
        }

        private void StartProjectionChange(CameraProjectionType from, CameraProjectionType to)
        {
            var shown = blending ? blendedProjection : BlendableProjection(from);
            var depth = FocusDepth();
            var wasFlat = from != CameraProjectionType.Perspective;
            var flat = to != CameraProjectionType.Perspective;
            if (!wasFlat && flat)
            {
                OrthoScale = OrthoScaleAt(depth);
                BuildOrthoProjection();
            }
            else if (wasFlat && !flat)
            {
                var matching = Math.Clamp(Width * PerspectiveProjection.M11 / (2 * OrthoScale.X), ZNear * 2, ZFar / 2);
                StepToFocus(depth, matching);
                if (turning)
                {
                    turnDistance = matching;
                }
            }

            blendFrom = shown;
            blending = blending || wasFlat != flat;
            changeElapsed = 0;
            changeTime = ProjectionTransitionTime;
        }

        private void StartIsometricTurn(bool toIsometric)
        {
            var wasTurned = isometricTurned;
            isometricTurned = toIsometric && TurnsToIsometric();
            QuaternionF target;
            if (isometricTurned)
            {
                if (!wasTurned && !turning)
                {
                    rotationBeforeIsometric = Rotation;
                }

                isometricRotation = IsometricRotation();
                target = isometricRotation;
            }
            else if (!toIsometric && wasTurned && TurnsToIsometric())
            {
                target = rotationBeforeIsometric;
            }
            else
            {
                return;
            }

            var depth = FocusDepth();
            turning = true;
            turnFrom = Rotation;
            turnTo = target;
            turnPivot = Standing + ForwardOf(Rotation) * depth;
            turnDistance = depth;
            turnElapsed = 0;
            turnTime = ProjectionTransitionTime;
        }

        private double FocusDepth()
        {
            var depth = Type.IsThirdPerson() && Subject != null
                ? (FindSubjectCenter() - Owner.Transform.WorldPosition).Length()
                : FocusDistance;
            return Math.Max(depth, ZNear * 2);
        }

        private Vector2F OrthoScaleAt(double depth) => new(
            (float)(Width * PerspectiveProjection.M11 / (2 * depth)),
            (float)(Height * PerspectiveProjection.M22 / (2 * depth)));

        private bool TurnsToIsometric() => Type == CameraType.Free;

        private Matrix4x4F BlendableProjection(CameraProjectionType type)
        {
            if (type == CameraProjectionType.Perspective)
            {
                return PerspectiveProjection;
            }

            // Reversed depth, as the perspective it flows from and into.
            return Matrix4x4.CreateOrthoLH<float>(Width, Height, OrthoFar, ZNear) * Matrix4x4.CreateScale<float>(OrthoScale.X, OrthoScale.Y, 1);
        }

        private void StepToFocus(double depth, double matching)
        {
            if (Type == CameraType.Free)
            {
                Standing += Forward * (depth - matching);
                FocusDistance = matching;
            }
            else if (Type.IsThirdPerson())
            {
                Radius *= matching / depth;
            }
        }

        private QuaternionF IsometricRotation()
        {
            var forward = Forward;
            var diagonal = new Vector3F(forward.X < 0 ? -1 : 1, 1, forward.Z < 0 ? -1 : 1) * IsometricAxis;
            return Quaternion.CreateLookToLH<float>(diagonal, Vector3F.Up);
        }

        private void TurnAbout(QuaternionF rotation)
        {
            Rotation = rotation;
            if (Type == CameraType.Free)
            {
                var view = Matrix4x4.CreateFromQuaternion<float>(rotation);
                Standing = turnPivot - new Vector3<double>(view.M13, view.M23, view.M33) * turnDistance;
            }
        }
        
        private void BuildUiProjection()
        {
            // Reversed depth: what is drawn on the screen through it is tested against the scene's depth. With no far
            // plane, its depth spans as far as a camera's sees by default.
            var far = float.IsFinite(ZFar) ? ZFar : UiDepthReach;
            UiProjection = Matrix4x4.CreateOrthoOffCenter<float>(0, Width, 0, Height, far, ZNear);
        }

        private void BuildPerspectiveFovX(float zNear, float zFar)
        {
            PerspectiveProjection = Matrix4x4.CreatePerspectiveFovX<float>(float.DegreesToRadians(Fov), (float)Width / Height, zNear, zFar);
        }

        private void BuildPerspectiveFovY(float zNear, float zFar)
        {
            PerspectiveProjection = Matrix4x4.CreatePerspectiveFovY<float>(float.DegreesToRadians(Fov), (float)Width / Height, zNear, zFar);
        }

        private void GetAxisFromViewMatrix()
        {
            Right = new Vector3<double>(ViewMatrix.M11, ViewMatrix.M21, ViewMatrix.M31);
            Up = new Vector3<double>(ViewMatrix.M12, ViewMatrix.M22, ViewMatrix.M32);
            Forward = new Vector3<double>(ViewMatrix.M13, ViewMatrix.M23, ViewMatrix.M33);
        }

        /// <inheritdoc />
        public void RotateAroundSelectedObject(QuaternionF newRotation, int time)
        {
            // A jump still under way is done at once: the turn is about what it flies to.
            if (!moveToObjectDone && flightTarget != null)
            {
                Standing = endingPosition;
                Rotation = flightTurnTo;
                moveToObjectDone = true;
                moveToDuration = 0;
            }

            rotationDuration = 0;
            rotationToSync = newRotation;
            rotationTime = time;
            rotationDone = false;
            startingRotation = Rotation;
            startingOffset = Standing;
            centerDistance = FocusDepth();
            var focus = Standing + ForwardOf(Rotation) * centerDistance;
            center = IsAtLookedAt(focus, centerDistance) ? focus : null;
            if (RidesOnSubject)
                TurnRoundSubject(newRotation);
            else
                Type = CameraType.Special;

            Owner.NotifyUpdated(TimeSpan.FromMilliseconds(time));
        }

        // Turned, such a camera stays on its subject: set free, it would be left behind as the subject goes on.
        private bool RidesOnSubject => Subject != null && (Type.IsThirdPerson() || Type == CameraType.FirstPerson);

        // As a turn by hand would take it there: its orbit no steeper, and back behind its subject when told to.
        private void TurnRoundSubject(QuaternionF newRotation)
        {
            center = null;
            if (Type != CameraType.ThirdPersonLocked)
                return;

            HoldRest();
            leftAlone = 0;
            returning = false;
            var steepness = OrbitSteepness(newRotation);
            var limited = Math.Clamp(steepness, -MaxOrbitSteepness, MaxOrbitSteepness);
            rotationToSync = Pitched(newRotation, (limited - steepness) * SteepnessPerPitch(newRotation));
        }

        private bool IsAtLookedAt(WorldPosition focus, double depth)
        {
            if (LookAtObject is not { } entity)
                return false;

            // Sent elsewhere or turned away since the jump, the camera has the focus off the object.
            MeasureInWorld(entity, out var middle, out var size);
            return (focus - middle).Length() <= Math.Max(size, depth) / 2;
        }

        private bool MeasureInWorld(Entity entity, out WorldPosition middle, out double size)
        {
            var pose = entity.Transform.GetWorldPose();
            var world = pose.Linear;
            var measured = entity.TryMeasureBounds(out var bounds, Owner);
            size = (measured ? Vector3<double>.Max(bounds.Size) : 0)
                   * Math.Max(world.Right.Length(), Math.Max(world.Up.Length(), world.Backward.Length()));
            middle = pose.Transform(measured ? bounds.Center : Vector3<double>.Zero);
            return size > 0;
        }

        /// <summary>Drops a turn or a flight still in progress, leaving the camera exactly where it got to. What a drag
        /// needs before it takes over: otherwise the animation keeps writing the rotation the drag is changing.</summary>
        public void CancelTravel()
        {
            if (rotationDone && moveToObjectDone) return;

            rotationDone = true;
            moveToObjectDone = true;
            rotationDuration = 0;
            moveToDuration = 0;
            if (!RidesOnSubject)
                SetFreeCamera();
        }

        public WorldPosition Destination =>
            moveToObjectDone ? WorldPosition : endingPosition;

        public QuaternionF DestinationRotation =>
            moveToObjectDone || flightTarget == null ? Rotation : flightTurnTo;

        /// <summary>What <see cref="JumpToObject"/> sent the camera to, on its way there and while it has that in its focus; null once it went or turned elsewhere.</summary>
        public Entity FindFocused()
        {
            if (!moveToObjectDone)
                return flightTarget != null ? LookAtObject : null;

            var depth = FocusDepth();
            return IsAtLookedAt(WorldPosition + ForwardOf(Rotation) * depth, depth) ? LookAtObject : null;
        }

        /// <summary>Takes the camera, with its flights and turns under way, along with a thing whose middle went
        /// <paramref name="from"/> here <paramref name="to"/> there as it made <paramref name="turn"/>. One hung on an
        /// entity stands where that takes it: only what it remembers of the world goes along, so the steadied view of a
        /// car on a planet that flies is of the car's way over the planet.</summary>
        public void Carry(WorldPosition from, WorldPosition to, Quaternion<double> turn)
        {
            if (Owner is not { } entity || GoesWithHost)
                return;

            CarryAlong(entity, from, to, turn);
        }

        private void CarryAlong(Entity entity, WorldPosition from, WorldPosition to, Quaternion<double> turn)
        {
            WorldPosition Carried(WorldPosition point) =>
                to + (turn.IsIdentity ? point - from : Vector3<double>.Transform(point - from, turn));

            SightUnder? CarriedUnder(SightUnder? told) => told is { } under
                ? under with { Level = Carried(under.Level), Up = Vector3<double>.Transform(under.Up, turn) }
                : null;

            if (entity.Owner == null)
                entity.Transform.Position = Carried(entity.Transform.Position);

            steadyCenter = steadyCenter is { } steadied ? Carried(steadied) : null;
            subjectWas = subjectWas is { } was ? Carried(was) : null;
            travelFrom = Carried(travelFrom);
            lastStanding = Carried(lastStanding);
            startingOffset = Carried(startingOffset);
            endingPosition = Carried(endingPosition);
            flownTo = flownTo is { } flown ? Carried(flown) : null;
            liftedTo = Carried(liftedTo);
            turnPivot = Carried(turnPivot);
            flightTarget = flightTarget is { } target ? Carried(target) : null;
            center = center is { } middle ? Carried(middle) : null;
            Ground = Ground is { } ground ? Carried(ground) : null;
            _sightUnder = CarriedUnder(_sightUnder);
            _sightUnderTold = CarriedUnder(_sightUnderTold);
            OrbitPivot = OrbitPivot is { } about ? Carried(about) : null;
            if (turn.IsIdentity)
                return;

            var back = Quaternion<double>.Conjugate(turn);
            QuaternionF Turned(QuaternionF view) =>
                Quaternion<double>.Normalize(Quaternion<double>.Multiply(view.As<double>(), back)).As<float>();
            Vector3F TurnedUp(Vector3F up) =>
                Vector3<double>.Normalize(Vector3<double>.Transform(up.As<double>(), turn)).As<float>();

            steadyTurn = steadyTurn is { } steadyView ? Turned(steadyView) : null;
            travelViewFrom = Turned(travelViewFrom);
            lastView = Turned(lastView);
            _zenith = _zenith is { } zenith ? TurnedUp(zenith) : null;
            // One in its subject's axes turns with that.
            if (Type == CameraType.ThirdPersonLocked || Type == CameraType.FirstPerson && Subject != null)
                return;

            var holdsVertical = Same(Rotation, _verticalFor);
            Rotation = Turned(Rotation);
            startingRotation = Turned(startingRotation);
            rotationToSync = Turned(rotationToSync);
            flightTurnFrom = Turned(flightTurnFrom);
            flightTurnTo = Turned(flightTurnTo);
            turnFrom = Turned(turnFrom);
            turnTo = Turned(turnTo);
            rotationBeforeIsometric = Turned(rotationBeforeIsometric);
            isometricRotation = Turned(isometricRotation);
            if (holdsVertical)
                SetVertical(TurnedUp(_vertical));
        }

        private void ContiniousRotation(AppTime appTime)
        {
            if (!rotationDone)
            {
                rotationDuration += appTime.FrameTime * 1000;
                var isLast = rotationDuration >= rotationTime;
                Rotation = isLast
                    ? rotationToSync
                    : QuaternionF.Lerp(startingRotation, rotationToSync, (float)rotationDuration / rotationTime);
                if (center is { } pivot)
                    Standing = pivot - ForwardOf(Rotation) * centerDistance;

                if (isLast)
                {
                    rotationDone = true;
                    rotationDuration = 0;
                    if (!RidesOnSubject)
                        SetFreeCamera();
                }
            }
        }

        /// <inheritdoc />
        /// <inheritdoc />
        public override void MoveTo(WorldPosition position, int time)
        {
            moveTime = time;
            moveToObjectDone = false;
            moveToDuration = 0;
            heldBack = 0;
            pace = 1;
            startingOffset = Standing;
            flownTo = null;
            endingPosition = position;
            flightTarget = null;
            center = null;
            Owner.NotifyUpdated(TimeSpan.FromMilliseconds(time));
        }

        /// <inheritdoc />
        public override void JumpToObject(Entity lookAtObject, int time)
        {
            LookAtObject = lookAtObject;
            moveTime = time;
            moveToDuration = 0;
            heldBack = 0;
            pace = 1;
            startingOffset = Standing;
            flownTo = null;
            var away = MeasureInWorld(lookAtObject, out var target, out var size) ? FramingDistance(size) : UnframedDistance;
            flightTarget = target;
            // A turn still under way goes on as the flight's own.
            flightTurnFrom = Rotation;
            flightTurnTo = rotationDone ? Rotation : rotationToSync;
            var forward = rotationDone ? (Vector3<double>)Forward : ForwardOf(rotationToSync);
            rotationDone = true;
            rotationDuration = 0;
            if (ProjectionType == CameraProjectionType.Perspective && DownThroughBody(lookAtObject, target, forward * away) is { } down)
            {
                flightTurnTo = LookingAlong(down);
                forward = down;
            }

            endingPosition = target - forward * away;
            LeavesHost |= RidesOnSubject;
            viewTurnsEntity |= RidesOnSubject;
            Type = CameraType.Free;
            FocusDistance = away;
            if (ProjectionType == CameraProjectionType.Ortho)
            {
                OrthoScale = OrthoScaleAt(away);
            }

            // Last: the flight starts once where it goes is known.
            moveToObjectDone = false;
        }

        private static Vector3<double>? DownThroughBody(Entity entity, WorldPosition target, Vector3<double> way)
        {
            // What stands on a body's far side has the body before it.
            for (var host = entity.Owner; host != null; host = host.Owner)
            {
                if (host.GetComponent<IHasBounds>() is not { IsSolid: true } body)
                    continue;

                var world = host.Transform.GetWorldPose();
                var half = body.Bounds.HalfExtent;
                var radius = Math.Min(half.X, Math.Min(half.Y, half.Z)) * world.Linear.Right.Length();
                var toCenter = world.Transform(body.Bounds.Center) - target;
                var behind = -Vector3<double>.Dot(toCenter, way) / way.LengthSquared();
                if (behind > 0 && (toCenter + way * Math.Min(behind, 1)).Length() < radius)
                    return Vector3<double>.Normalize(toCenter);
            }

            return null;
        }

        private QuaternionF LookingAlong(Vector3<double> forward)
        {
            var up = Math.Abs(Vector3<double>.Dot(forward, Up)) < 0.99 ? Up : Right;
            return Quaternion.CreateLookToLH<float>(forward.As<float>(), up.As<float>());
        }

        // From the center: out of the body, then far enough back for a diameter in the world to fill the field of view
        // (Fov is in degrees), with the margin.
        private double FramingDistance(double size) =>
            (size / 2 + size / (2 * Math.Tan(float.DegreesToRadians(Fov / 2)))) * FramingMargin;

        private double Paced(double milliseconds)
        {
            var most = heldBack < MostHeldBackMilliseconds ? paceTold : 1;
            // Slowed at once, and picked up gradually: what is made comes in steps.
            pace = Math.Min(most, pace + milliseconds / 1000 / PaceRiseSeconds);
            heldBack += milliseconds * (1 - pace);
            if (pace < 1)
                Owner.NotifyUpdated(TimeSpan.FromMilliseconds(moveTime));

            return milliseconds * pace;
        }

        private void MoveToPoint(AppTime appTime)
        {
            if (!moveToObjectDone)
            {
                moveToDuration += Paced(appTime.FrameTime * 1000);
                FollowFlightTarget();
                var weight = Math.Min(moveToDuration / moveTime, 1);
                if (flightTarget != null && flightTurnTo != flightTurnFrom)
                    Rotation = weight < 1 ? QuaternionF.Slerp(flightTurnFrom, flightTurnTo, Eased(weight)) : flightTurnTo;

                Standing = flightTarget is { } target
                    ? FlightPoint(target, weight)
                    : WorldPosition.Lerp(startingOffset, endingPosition, weight);
                if (moveToDuration >= moveTime)
                {
                    Standing = endingPosition;
                    flownTo = flightTarget != null ? endingPosition : null;
                    liftedTo = Standing;
                    moveToObjectDone = true;
                    moveToDuration = 0;
                    SetFreeCamera();
                }
            }
        }

        private void FollowFlightTarget()
        {
            if (flightTarget is not { } aimed || LookAtObject is not { } subject
                || !MeasureInWorld(subject, out var now, out _))
            {
                return;
            }

            endingPosition += now - aimed;
            flightTarget = now;
        }

        // Where a jump's camera is a share of the way through its flight, eased in and out: round the target, its distance
        // from it shrinking by the same share each moment - so from far out the body grows all the way rather than
        // appearing at the end - while it swings round to the side it ends on.
        private WorldPosition FlightPoint(WorldPosition target, double weight)
        {
            var from = startingOffset - target;
            var to = endingPosition - target;
            var fromLength = from.Length();
            var toLength = to.Length();
            if (!(fromLength > 0) || !(toLength > 0))
            {
                return WorldPosition.Lerp(startingOffset, endingPosition, weight);
            }

            var eased = weight * weight * (3 - 2 * weight);
            var length = fromLength * Math.Pow(toLength / fromLength, eased);
            var start = from / fromLength;
            var end = to / toLength;
            var cosine = Math.Clamp(Vector3<double>.Dot(start, end), -1, 1);
            // The way round toward the end's side; any way round when it is straight across the target.
            var across = end - start * cosine;
            if (across.LengthSquared() < 1e-12)
            {
                across = Vector3<double>.Cross(start, Up);
            }

            if (across.LengthSquared() < 1e-12)
            {
                across = Vector3<double>.Cross(start, Right);
            }

            var angle = Math.Acos(cosine) * eased;
            var side = start * Math.Cos(angle) + Vector3<double>.Normalize(across) * Math.Sin(angle);
            return target + side * length;
        }

        public override void Update(AppTime appTime)
        {
            // Built in Initialize only, the projections held the field of view and planes a camera was made with, while
            // whatever reads ZNear or ZFar directly moved on with an edit.
            if (ProjectionStale && initialized && Width > 0 && Height > 0)
            {
                ProjectionStale = false;
                BuildPerspectiveFoV();
                BuildOrthoProjection();
                BuildUiProjection();
            }

            // What was told since the last update is this frame's; the next is told anew.
            SurfaceDistance = surfaceTold;
            surfaceTold = double.PositiveInfinity;
            standingGround = Ground is { } own && (groundTold is not { } told
                                                   || Vector3<double>.Dot(own - told, Upward.As<double>()) > 0)
                ? own
                : groundTold;
            groundTold = null;
            _sight = sightTold;
            sightTold = double.PositiveInfinity;
            _sightUnder = _sightUnderTold;
            _sightUnderTold = null;

            TakeOrbitFromWhereMoved();
            FollowEntityTurn();
            FollowProjection(appTime);
            FollowLeveling(appTime);

            // Mouse-look multiplies into the rotation, and a non-unit quaternion scales the rotation matrix, shrinking the
            // third-person offset until the camera sat inside its subject. Only a drifted one is normalized: normalizing
            // a unit one moves it by an ulp each frame - a change every frame, and a view past straight down.
            if (!Rotation.IsNormalized)
            {
                Rotation = QuaternionF.Normalize(Rotation);
            }

            MoveToPoint(appTime);
            paceTold = 1;
            LiftOverGround();

            // Whatever the camera type is. It used to tick only inside the Special branch, so the orientation gizmo
            // armed a turn the free camera never performed - the click registered and nothing moved.
            ContiniousRotation(appTime);
            if (Type == CameraType.Free)
            {
                ViewMatrix = Matrix4x4.CreateFromQuaternion<float>(Rotation);
                //ViewMatrix =  Matrix4x4F.LookAtRH(new Vector3F(0, 0, 0), Vector3F.Zero, Vector3F.Up);
                //ViewMatrix.Transpose();
            }
            else if (Type == CameraType.FirstPerson)
            {
                if (Subject == null)
                {
                    SetFreeCamera();
                    ViewMatrix = Matrix4x4.CreateFromQuaternion<float>(Rotation);
                }
                else
                {
                    ViewMatrix = Matrix4x4.CreateFromQuaternion<float>(QuaternionF.Multiply(Rotation, SyncRotationWithEntityForwardLH()));
                }
            }
            else if (Type == CameraType.Special)
            {
                ViewMatrix = Matrix4x4.CreateFromQuaternion<float>(Rotation);
            }
            else
            {
                // A subject that has gone away leaves an orbit around nowhere.
                if (Subject == null)
                {
                    SetFreeCamera();
                    ViewMatrix = Matrix4x4.CreateFromQuaternion<float>(Rotation);
                    return;
                }

                FollowSubjectSteadily(appTime.FrameTime);
                SwingBack(appTime.FrameTime);
                StandLockedUpright();
                var back = OrbitBack(out var rotMatrix);
                back = StandInOrbit(back);

                ViewMatrix = Matrix4x4.CreateLookAtLH<float>(
                    Vector3F.Zero,
                    (LookPoint is { } lookAt ? lookAt - Owner.Transform.Position : back).As<float>(),
                    new Vector3F(rotMatrix.M12, rotMatrix.M22, rotMatrix.M32));

            }

            FollowHost(appTime);
            GetAxisFromViewMatrix();
            UpdateFrustum();
            _viewProjectionMatrix = ViewMatrix * ProjectionMatrix;
        }

        /// <summary>
        /// Puts a camera orbiting a subject back in its place round it at once: for after the subject moved or turned
        /// within a frame, past the camera's own <see cref="Update"/>, so nothing is drawn with the camera swung along. A
        /// free orbit keeps its view; one locked behind its subject turns its view with it. Does nothing for any other
        /// camera.
        /// </summary>
        public void Reorbit()
        {
            if (!Type.IsThirdPerson() || Subject == null)
            {
                return;
            }

            TakeOrbitFromWhereMoved();
            FollowSubjectSteadily(null);
            StandLockedUpright();
            var back = OrbitBack(out var rotMatrix);
            back = StandInOrbit(back);
            if (Type == CameraType.ThirdPersonLocked && !traveling)
            {
                ViewMatrix = Matrix4x4.CreateLookAtLH<float>(
                    Vector3F.Zero,
                    (LookPoint is { } lookAt ? lookAt - Owner.Transform.Position : back).As<float>(),
                    new Vector3F(rotMatrix.M12, rotMatrix.M22, rotMatrix.M32));
                GetAxisFromViewMatrix();
                UpdateFrustum();
                _viewProjectionMatrix = ViewMatrix * ProjectionMatrix;
            }
        }

        private bool InPlayedScene => Owner?.Scene is { IsPlayed: true };

        // Before a turn by hand in the game: where it stood behind its subject is remembered, once, to swing back to.
        private void HoldRest()
        {
            if (InPlayedScene && restOrbit == null)
            {
                restOrbit = Rotation;
            }
        }

        // Left alone past its delay in the game while its subject goes along, it swings back to where it stood behind
        // it; with its subject standing, only when told to.
        private void SwingBack(double seconds)
        {
            var at = Subject.Transform.WorldPosition;
            var was = subjectWas;
            subjectWas = at;
            if (Type != CameraType.ThirdPersonLocked || !InPlayedScene)
            {
                restOrbit = null;
                return;
            }

            if (restOrbit is not { } rest || seconds <= 0)
            {
                return;
            }

            var going = was is { } before && (at - before).Length() > ReturnSpeed * seconds;
            leftAlone = going ? leftAlone + seconds : 0;
            if (!returning && (!ReturnsOnItsOwn || ReturnDelay <= 0 || leftAlone < ReturnDelay))
            {
                return;
            }

            var held = Rotation;
            if (QuaternionF.Dot(held, rest) < 0)
            {
                held = -held;
            }

            var keep = Math.Exp(-seconds / Math.Max(ReturnTime, 1e-3f));
            Rotation = QuaternionF.Normalize(QuaternionF.Slerp(held, rest, (float)(1 - keep)));
            if (QuaternionF.Dot(Rotation, rest) > 0.9999999f)
            {
                Rotation = rest;
                restOrbit = null;
                returning = false;
            }
        }

        /// <summary>Swings a camera locked behind its subject and turned round it by hand in the game back behind it now,
        /// over <see cref="ReturnTime"/>, whether or not it <see cref="ReturnsOnItsOwn"/>.</summary>
        public void ReturnBehind()
        {
            if (Type == CameraType.ThirdPersonLocked && restOrbit != null)
            {
                returning = true;
            }
        }

        private Vector3<double> OrbitBack(out Matrix4x4F rotMatrix)
        {
            var turn = Type == CameraType.ThirdPersonLocked
                ? QuaternionF.Multiply(Rotation, SteadySubjectTurn())
                : Rotation;
            rotMatrix = Matrix4x4.CreateFromQuaternion<float>(turn);
            return Vector3<double>.Multiply(new Vector3<double>(rotMatrix.M13, rotMatrix.M23, rotMatrix.M33), Radius);
        }

        // A camera locked behind its subject has no roll: one its rotation came with - from a file, the inspector or a swing
        // back - is taken out about the way it looks. Its rotation is in its subject's axes laid level, down the second.
        private void StandLockedUpright()
        {
            if (Type != CameraType.ThirdPersonLocked)
                return;

            var view = Matrix4x4.CreateFromQuaternion<float>(Rotation);
            var isUpright = MathF.Abs(view.M21) < UprightTolerance && view.M22 >= 0;
            if (!isUpright && MathF.Abs(view.M23) < MaxLevelPitchSine)
                Rotation = Quaternion.CreateLookToLH<float>(new Vector3F(view.M13, view.M23, view.M33), Vector3F.UnitY);
        }

        // Put in its place round its subject, over the ground; what it looks along from there. Its place is set once,
        // and only when it is another: each set is a change of the scene.
        private Vector3<double> StandInOrbit(Vector3<double> back)
        {
            var stood = Owner.Transform.Position;
            var place = FindPlaceInOrbit(back);
            // In the world, as far from where it stands as its host's space has it.
            var fromStood = Owner.Owner is { } host
                ? Vector3<double>.TransformNormal(place - stood, host.Transform.GetWorldPose().Linear)
                : place - stood;
            var inWorld = Owner.Transform.WorldPosition + fromStood;
            back = LiftOrbitOverGround(back, inWorld, ref place);
            var rounding = inWorld.ToVector().Length() * PlacePrecision
                + Math.Min(Radius * OrbitPrecision, MaxOrbitRounding);
            if ((place - stood).Length() > rounding)
            {
                Owner.Transform.Position = place;
            }

            placedInOrbit = Owner.Transform.Position;
            return back;
        }

        // In the subject's space, from its CENTER: an offset from the origin orbits whatever point the model was authored
        // around, not the thing on screen. The offset is the view's, in the world: turned back by the host's own turn, so
        // a host turned - by the rotation tool, say - does not swing a free orbit round.
        private WorldPosition FindPlaceInOrbit(Vector3<double> back)
        {
            var center = FindLocalSubjectCenter().As<double>();
            var fromCenter = back.As<float>() - EntityRotationMatrix.Up * (float)steadyLift;
            return new WorldPosition(center - Vector3F.TransformNormal(fromCenter, HostTurnBack()).As<double>());
        }

        // Placed round its subject into the ground, it is lifted straight up out of it; what it looks along to see its
        // subject still, given what it looked along - back as it was when it stands clear.
        private Vector3<double> LiftOrbitOverGround(Vector3<double> back, WorldPosition inWorld,
            ref WorldPosition place)
        {
            if (standingGround is not { } ground)
            {
                return back;
            }

            var up = Upward.As<double>();
            var under = -Vector3<double>.Dot(inWorld - ground, up);
            if (!(under > 0))
            {
                return back;
            }

            // Into the host's space by its whole world matrix: a scaled host scales what is put under it.
            var intoHost = Owner.Owner is { } host
                ? Matrix4x4<double>.Invert(host.Transform.GetWorldPose().Linear)
                : Matrix4x4<double>.Identity;
            place += Vector3<double>.TransformNormal(up * under, intoHost);
            // As far as it truly stood - a scaled host stands it farther than its orbit - then lifted.
            var fromHost = Owner.Owner is { } scaled
                ? Vector3<double>.TransformNormal(
                    Vector3F.TransformNormal(back.As<float>(), HostTurnBack()).As<double>(),
                        scaled.Transform.GetWorldPose().Linear)
                : back;
            return Vector3<double>.Normalize(back) * fromHost.Length() - up * under;
        }

        private QuaternionF SteadySubjectTurn() => steadyTurn ?? LevelSubjectTurn();

        // Which way the subject faces, laid level: leaning on a slope, it does not lean the view of a camera locked behind
        // it. On its nose or tail, the way its top or its underside faces.
        private QuaternionF LevelSubjectTurn()
        {
            var turn = EntityRotationMatrix;
            // A view's second axis is its down, and the subject's there is its underside.
            var down = Down;
            var steepness = Vector3F.Dot(turn.Forward, down);
            var level = turn.Forward - down * steepness;
            if (level.Length() < 0.2f)
            {
                var underside = turn.Up * -MathF.Sign(steepness);
                level = underside - down * Vector3F.Dot(underside, down);
            }

            return Quaternion.CreateLookToLH<float>(Vector3F.Normalize(level), down);
        }

        /// <summary>
        /// Brings the steadied subject up to date: by <paramref name="seconds"/> of catching up, or none - after the
        /// subject moved within a frame - so the camera moves with it as far as it had followed it.
        /// </summary>
        private void FollowSubjectSteadily(double? seconds)
        {
            var subject = Subject;
            var turn = LevelSubjectTurn();
            var center = FindSubjectCenter();
            var up = EntityRotationMatrix.Up.As<double>();
            var fresh = subject != steadySubject || steadyTurn == null || steadyCenter == null;
            if (!fresh)
            {
                steadyLift += Vector3<double>.Dot(steadyCenter.Value - center, up);
                if (seconds is { } dt)
                {
                    if (dt <= 0 || Steadiness <= 0)
                    {
                        fresh = true;
                    }
                    else
                    {
                        var keep = Math.Exp(-dt / Steadiness);
                        var held = steadyTurn.Value;
                        if (QuaternionF.Dot(held, turn) < 0)
                        {
                            held = -held;
                        }

                        held = QuaternionF.Normalize(QuaternionF.Slerp(held, turn, (float)(1 - keep)));
                        steadyTurn = (held - turn).Length() < SettledTurn ? turn : held;
                        steadyLift *= keep;
                    }
                }

                // Put somewhere else, or turned right round, it is not followed there: it is there.
                if (Math.Abs(steadyLift) > Math.Max(Radius, 1) || Math.Abs(QuaternionF.Dot(steadyTurn.Value, turn)) < 0.5f)
                {
                    fresh = true;
                }
            }

            if (fresh)
            {
                steadyTurn = turn;
                steadyLift = 0;
            }

            steadyCenter = center;
            steadySubject = subject;
        }

        /// <summary>For after a camera was given its place, turn and <see cref="CameraBase.Radius"/> together, as a
        /// scene is put back: they are its orbit as they are, not a move of the camera to take another orbit
        /// from.</summary>
        public void TakeOrbitAsGiven()
        {
            placedInOrbit = null;
            steadyTurn = null;
            steadyLift = 0;
            steadyCenter = null;
        }

        /// <summary>
        /// A camera orbiting its subject that something else moved - the move tool, an edit of its position - stays where
        /// it was put: how far it is from the subject's center becomes its orbit's radius, and the way to it
        /// its orbit's angle, the view still on the subject. A level view stays level; a rolled one keeps its roll.
        /// </summary>
        private void TakeOrbitFromWhereMoved()
        {
            if (!Type.IsThirdPerson() || Subject == null || Owner?.Owner == null)
            {
                placedInOrbit = null;
                return;
            }

            var standing = Owner.Transform.Position;
            if (placedInOrbit is not { } placed || standing == placed)
            {
                return;
            }

            TakeOrbitAsGiven();
            var center = FindLocalSubjectCenter().As<double>();
            var fromCenter = standing.ToVector() - center;
            // The offset is in the host's space; the orbit's is the world's, turned by the host.
            var hostTurn = Matrix4x4F.Transpose(HostTurnBack());
            var back = -Vector3F.TransformNormal(fromCenter.As<float>(), hostTurn);
            var distance = back.Length();
            if (!(distance > 1e-4f) || !float.IsFinite(distance))
            {
                return;
            }

            OrbitBack(out var rotMatrix);
            // Left as it is, the up of a view looking down would lean as the view turns to another side.
            var wasLevel = MathF.Abs(AlongAxis(rotMatrix, 1, Down)) < LeanTolerance && AlongAxis(rotMatrix, 2, Down) >= 0;
            var up = wasLevel ? Down : new Vector3F(rotMatrix.M12, rotMatrix.M22, rotMatrix.M32);
            var direction = back / distance;
            if (Math.Abs(Vector3F.Dot(direction, Vector3F.Normalize(up))) > 0.999f)
            {
                up = Vector3F.Normalize(Vector3F.Cross(direction, new Vector3F(rotMatrix.M11, rotMatrix.M21, rotMatrix.M31)));
            }

            var turn = Quaternion.CreateLookToLH<float>(direction, up);
            Rotation = QuaternionF.Normalize(Type == CameraType.ThirdPersonLocked
                ? QuaternionF.Multiply(turn, QuaternionF.Conjugate(LevelSubjectTurn()))
                : turn);
            Radius = distance;
        }

        private static bool Same(QuaternionF a, QuaternionF b) =>
            Math.Abs(QuaternionF.Dot(a, b)) > 0.99999f * a.Length() * b.Length();

        private void FollowHost(AppTime appTime)
        {
            var subject = Subject;
            var standing = Owner.Transform.WorldPosition;
            ViewMatrix.Decompose(out _, out QuaternionF view, out _);
            if (!subjectShown)
            {
                shownSubject = subject;
                subjectShown = true;
            }
            else if (subject != shownSubject)
            {
                shownSubject = subject;
                ForgetSubjectCenter();
                travelFrom = lastStanding;
                travelViewFrom = lastView;
                travelElapsed = 0;
                traveling = true;
            }

            if (traveling)
            {
                travelElapsed += appTime.FrameTime * 1000;
                var done = HostChangeTime > 0 ? Math.Min(travelElapsed / HostChangeTime, 1) : 1;
                var eased = done * done * (3 - 2 * done);
                TravelOffset = (travelFrom - standing) * (1 - eased);
                view = QuaternionF.Slerp(travelViewFrom, view, (float)eased);
                ViewMatrix = Matrix4x4.CreateFromQuaternion<float>(view);
                if (done >= 1)
                {
                    traveling = false;
                    TravelOffset = Vector3<double>.Zero;
                }
            }

            lastStanding = standing + TravelOffset;
            lastView = view;
        }

        /// <inheritdoc />
        public override void SetAbsoluteRotation(float angleX, float angleY, float angleZ)
        {
            if (Type != CameraType.ThirdPersonLocked)
            {
                Rotation = Quaternion.CreateFromYawPitchRoll<float>(angleY, angleX, angleZ);
            }
            else
            {
                Rotation = Quaternion.CreateFromYawPitchRoll<float>(0, angleX, 0);
            }
        }

        /// <inheritdoc />
        public override void TranslateRight(Double relativeX)
        {
            if (Type == CameraType.Free)
            {
                Standing += Vector3<double>.Multiply(Right, relativeX);
            }
        }

        /// <inheritdoc />
        public override void TranslateUp(Double relativeY)
        {
            if (Type == CameraType.Free)
            {
                Standing += Vector3<double>.Multiply(Up, relativeY);
            }
        }

        /// <inheritdoc />
        public override void TranslateForward(Double relativeZ)
        {
            if (Type == CameraType.Free && ProjectionType == CameraProjectionType.Ortho)
            {
                ScaleOrtho(Math.Exp(relativeZ / FocusDepth()));
            }
            else if (Type == CameraType.Free)
            {
                Standing += Vector3<double>.Multiply(Forward, relativeZ);
                var focus = FocusDistance - relativeZ;
                if (focus >= Math.Max(FocusFloor, ZNear * 2) || focus > FocusDistance)
                {
                    FocusDistance = Math.Min(focus, ZFar / 2);
                }
            }
            else if (Type == CameraType.FirstPerson)
            {
                //@TODO implement
            }
            else
            {
                Radius -= relativeZ;
            }
        }

        /// <summary>
        /// Wheel notches, forward positive: what the camera looks at grows by <see cref="CameraBase.ZoomStep"/> a notch,
        /// evenly however near or far. A flat view scales <see cref="CameraBase.OrthoScale"/>, without limit; a free camera
        /// in perspective comes that much nearer the point at its focus distance, and past a meter short of it pushes the
        /// point on ahead; a camera orbiting a subject comes nearer it.
        /// </summary>
        public void Zoom(double notches)
        {
            if (ProjectionType == CameraProjectionType.Ortho)
            {
                ScaleOrtho(Math.Pow(ZoomStep, notches));
            }
            else if (Type == CameraType.Free)
            {
                TranslateForward(FocusDistance * (1 - Math.Pow(ZoomStep, -notches)));
            }
            else if (Type.IsThirdPerson())
            {
                Radius = Math.Max(Radius * Math.Pow(ZoomStep, -notches), ZNear * 2);
            }
        }

        /// <summary>
        /// Wheel notches as <see cref="Zoom"/>, toward what is under <paramref name="pixel"/> rather than the middle of
        /// the view: that point stays under the pixel, as a canvas zooms to the pointer. <paramref name="depth"/> is how
        /// far ahead it is along the camera's forward axis - what the pointer is over, or the focus distance over
        /// nothing. A flat view scales and slides across so the point keeps its place; a free camera in perspective
        /// moves along the ray through the pixel, as far as <see cref="Zoom"/> would toward its focus; a camera orbiting
        /// a subject comes nearer it, as before.
        /// </summary>
        public void ZoomAt(double notches, Vector2F pixel, double depth)
        {
            if (Type != CameraType.Free)
            {
                Zoom(notches);
                return;
            }

            if (ProjectionType == CameraProjectionType.Ortho)
            {
                // A pixel is 1 / scale units across: the point (pixel - middle) pixels from the middle keeps its place
                // when the camera slides toward it by what the pixels it is away from the middle shrank by.
                var before = OrthoScale;
                ScaleOrtho(Math.Pow(ZoomStep, notches));
                var after = OrthoScale;
                if (after == before)
                {
                    return;
                }

                TranslateRight((pixel.X - Width / 2.0) * (1.0 / before.X - 1.0 / after.X));
                TranslateUp((pixel.Y - Height / 2.0) * (1.0 / before.Y - 1.0 / after.Y));
                return;
            }

            var direction = Vector3.Normalize(PickRay.FromCamera(this, pixel).Ray.Direction.As<double>());
            var ahead = Vector3<double>.Dot(direction, Forward);
            // Written so a NaN fails it too: a ray or a depth that is no number zooms to the middle rather than moving
            // the camera to NaN.
            if (!(ahead > 1e-6) || !double.IsFinite(depth))
            {
                Zoom(notches);
                return;
            }

            // A share of the way along the ray to the point, the way counted no shorter than the focus floor, so the
            // wheel still moves the camera on past a point at its feet.
            var floor = Math.Max(FocusFloor, ZNear * 2);
            var reach = Math.Max(depth, floor) / ahead;
            var step = reach * (1 - Math.Pow(ZoomStep, -notches));
            Standing += Vector3<double>.Multiply(direction, step);
            var focus = FocusDistance - step * ahead;
            if (focus >= floor || focus > FocusDistance)
            {
                FocusDistance = Math.Min(focus, ZFar / 2);
            }
        }

        /// <inheritdoc />
        public override void RotateRelativeXY(float angleX, float angleY)
        {
            if ((Type == CameraType.ThirdPersonFree) || (Type == CameraType.ThirdPersonFreeAlt) ||
                (Type == CameraType.ThirdPersonLocked))
            {
                angleX = -angleX;
                angleY = -angleY;
            }

            if (Type == CameraType.FirstPerson)
            {
                //@TODO implement
            }
            else if (Type == CameraType.ThirdPersonLocked)
            {
                HoldRest();
                angleX = OrbitPitch(angleX);
                // Up and down about its own right, round about the vertical: its orbit is in its subject's axes laid level.
                Rotation =
                   QuaternionF.Multiply(Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(angleX)),
                      Rotation);
                Rotation = QuaternionF.Multiply(Rotation, Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, float.DegreesToRadians(angleY)));
                leftAlone = 0;
                returning = false;
            }
            else if (Type == CameraType.ThirdPersonFreeAlt)
            {
                Rotation =
                   QuaternionF.Multiply(Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(angleX)),
                      Rotation);
                Rotation = QuaternionF.Multiply(Rotation, Quaternion.CreateFromAxisAngle<float>(HostUpVector, float.DegreesToRadians(angleY)));
            }
            else if (Type == CameraType.Free)
            {
                TurnLevel(angleX, angleY);
            }
            else
            {
                Rotation =
                   QuaternionF.Multiply(Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(angleX)), Rotation);
                Rotation =
                   QuaternionF.Multiply(Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, float.DegreesToRadians(angleY)), Rotation);
            }
        }

        /// <summary>Turns a free camera about itself as <see cref="Orbit"/> turns it about a point, in the same style.</summary>
        public void Look(float pitchDegrees, float yawDegrees, CameraOrbitStyle style)
        {
            if (Type == CameraType.Free)
                Turn(pitchDegrees, yawDegrees, style);
        }

        private void Turn(float pitchDegrees, float yawDegrees, CameraOrbitStyle style)
        {
            if (style == CameraOrbitStyle.Turntable || HoldsIsometric())
            {
                TurnLevel(pitchDegrees, yawDegrees);
                return;
            }

            StopLeveling();
            DropVertical();
            Rotation = QuaternionF.Multiply(
                Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, float.DegreesToRadians(yawDegrees)),
                Pitched(Rotation, pitchDegrees));
        }

        private Vector3F FindVertical()
        {
            // With no planet or star about, the world's up is the only one.
            if (_leveling || HoldsIsometric() || _zenith == null && double.IsInfinity(SurfaceDistance))
                return -Down;

            if (_zenith is { } up && !IsRolledOver(up))
                return up;

            // Gone from a planet, the camera goes on by the planet's up for as long as nothing else turns it.
            if (Same(Rotation, _verticalFor))
                return _vertical;

            // Turned by the orientation gizmo, say, or by a file: by the world's up, or else its own.
            var view = Matrix4x4.CreateFromQuaternion<float>(Rotation);
            var isLevel = _zenith == null && MathF.Abs(AlongAxis(view, 1, WorldUp)) < LevelTolerance
                                          && AlongAxis(view, 2, WorldUp) <= LevelTolerance;
            return isLevel ? WorldUp : -new Vector3F(view.M12, view.M22, view.M32);
        }

        /// <summary>Has the camera, as it looks now, turn by hand about <paramref name="vertical"/> in space, until something else turns it.</summary>
        public void SetVertical(Vector3F vertical)
        {
            _vertical = vertical;
            _verticalFor = Rotation;
        }

        private void DropVertical() => _verticalFor = default;

        private bool IsRolledOver(Vector3F up)
        {
            // By more than 45 degrees either way; never looking straight up or down, where no way is level.
            var view = Matrix4x4.CreateFromQuaternion<float>(Rotation);
            return MathF.Abs(AlongAxis(view, 3, up)) < MaxLevelPitchSine
                   && -AlongAxis(view, 2, up) < MathF.Abs(AlongAxis(view, 1, up));
        }

        private void TurnLevel(float pitchDegrees, float yawDegrees)
        {
            var down = -FindVertical();
            var yaw = Quaternion.CreateFromAxisAngle<float>(down, float.DegreesToRadians(yawDegrees));
            if (HoldsIsometric())
            {
                if (yawDegrees == 0)
                {
                    return;
                }

                var depth = FocusDepth();
                var pivot = Standing + ForwardOf(Rotation) * depth;
                Rotation = QuaternionF.Multiply(Rotation, yaw);
                Standing = pivot - ForwardOf(Rotation) * depth;
                isometricRotation = Rotation;
                return;
            }

            var turned = QuaternionF.Multiply(Rotation, yaw);
            Rotation = turned;
            SetVertical(-down);
            if (pitchDegrees == 0)
            {
                return;
            }

            var before = Matrix4x4.CreateFromQuaternion<float>(turned);
            var steepness = MathF.Abs(AlongAxis(before, 3, down));
            var upright = AlongAxis(before, 2, down) >= -UprightTolerance;
            var share = 1f;
            for (var i = 0; i < 12; i++)
            {
                var pitched = Pitched(turned, pitchDegrees * share);
                var view = Matrix4x4.CreateFromQuaternion<float>(pitched);
                var steep = MathF.Abs(AlongAxis(view, 3, down));
                if ((steep < MaxLevelPitchSine || steep < steepness) && (!upright || AlongAxis(view, 2, down) >= 0))
                {
                    Rotation = pitched;
                    SetVertical(-down);
                    return;
                }

                share /= 2;
            }
        }

        /// <summary>Turns a free camera upright about the way it looks, flowing into it over
        /// <see cref="CameraBase.ProjectionTransitionTime"/>: the horizon level and the camera right side up again after
        /// a trackball rolled it or took it over the top. Each frame takes off a share of the roll left - a roll alone,
        /// about the way it looks then - so the look or a turntable orbit meanwhile, which keep the roll as they find
        /// it, go on with it, and it ends level all the same. A roll by hand or a trackball drag ends it where it got
        /// to, as does a rotation set from elsewhere that changes how far the camera leans. A turn of the view under
        /// way - into or out of isometric, by the orientation gizmo - it waits out; a view turned isometric keeps the
        /// way it will turn back to upright instead. Nothing for a camera looking straight up or down, where no way is
        /// level, or for one that cannot orbit.</summary>
        public void Level()
        {
            if (!CanOrbit)
            {
                return;
            }

            if (isometricTurned)
                rotationBeforeIsometric = StraightenUp(rotationBeforeIsometric);

            if (HoldsIsometric() || (!IsTurningOnItsOwn() && UprightOf(Rotation) is null))
                return;

            _leveling = true;
            _levelElapsed = 0;
            _leveledLean = MeasureLean(Rotation);
            _waitedForTurn = false;
            Owner.NotifyUpdated(TimeSpan.FromMilliseconds(ProjectionTransitionTime));
        }

        // The rotation stood upright, looking the same way, however near it is already; null looking too near straight
        // up or down.
        private QuaternionF? UprightOf(QuaternionF rotation)
        {
            var view = Matrix4x4.CreateFromQuaternion<float>(rotation);
            var forward = new Vector3F(view.M13, view.M23, view.M33);
            if (MathF.Abs(Vector3F.Dot(forward, Down)) >= MaxLevelPitchSine)
                return null;

            return Quaternion.CreateLookToLH<float>(forward, Down);
        }

        private float MeasureLean(QuaternionF rotation) =>
            AlongAxis(Matrix4x4.CreateFromQuaternion<float>(rotation), 1, Down);

        private QuaternionF StraightenUp(QuaternionF rotation) => UprightOf(rotation) ?? rotation;

        private static float AlongAxis(Matrix4x4F view, int axis, Vector3F way) => axis switch
        {
            // A view's first column is its right, its second its down, its third the way it looks.
            1 => view.M11 * way.X + view.M21 * way.Y + view.M31 * way.Z,
            2 => view.M12 * way.X + view.M22 * way.Y + view.M32 * way.Z,
            _ => view.M13 * way.X + view.M23 * way.Y + view.M33 * way.Z
        };

        private bool IsTurningOnItsOwn() => turning || !rotationDone;

        private void FollowLeveling(AppTime appTime)
        {
            if (!_leveling)
                return;

            var turningOnItsOwn = IsTurningOnItsOwn();
            if (turningOnItsOwn || _waitedForTurn)
                _leveledLean = MeasureLean(Rotation);

            _waitedForTurn = turningOnItsOwn;
            if (turningOnItsOwn)
                return;

            var isometric = HoldsIsometric();
            if (!CanOrbit || isometric || UprightOf(Rotation) is not { } upright
                || MathF.Abs(MeasureLean(Rotation) - _leveledLean) > 1e-4f)
            {
                if (isometric)
                    rotationBeforeIsometric = StraightenUp(rotationBeforeIsometric);

                _leveling = false;
                return;
            }

            var before = Eased(Done(_levelElapsed, ProjectionTransitionTime));
            _levelElapsed += appTime.FrameTime * 1000;
            var after = Eased(Done(_levelElapsed, ProjectionTransitionTime));
            var share = before >= 1 ? 1 : (after - before) / (1 - before);
            Rotation = QuaternionF.Slerp(Rotation, upright, share);
            _leveledLean = MeasureLean(Rotation);
            _leveling = after < 1;
        }

        private void StopLeveling() => _leveling = false;

        /// <summary>Whether <see cref="Orbit"/> turns this camera: a free one, on its own or under a host - a flight
        /// or a turn under way is dropped for it - not one that follows its host.</summary>
        public bool CanOrbit => Owner != null && !Type.IsThirdPerson() && Type != CameraType.FirstPerson;

        /// <summary>Turns a free camera about <paramref name="pivot"/>, a point in the world, by
        /// <paramref name="pitchDegrees"/> up and down and <paramref name="yawDegrees"/> sideways, as
        /// <see cref="RotateRelativeXY"/> turns it about itself: the pivot stays where it is on the screen. A turn or a
        /// flight under way is dropped. An isometric view stays isometric: only about the vertical, whatever the style.
        /// Nothing for a camera that cannot orbit (<see cref="CanOrbit"/>).</summary>
        public void Orbit(WorldPosition pivot, float pitchDegrees, float yawDegrees, CameraOrbitStyle style)
        {
            if (!CanOrbit)
            {
                return;
            }

            CancelTravel();
            // Where the camera stands from the pivot, in the axes of its view: the same after the turn. In doubles: the
            // pivot may be far off, and a long drag would wear a float offset down frame by frame.
            var fromPivot = WorldPosition - pivot;
            var inView = Vector3<double>.TransformNormal(fromPivot, Matrix4x4.CreateFromQuaternion<float>(Rotation).As<double>());
            Turn(pitchDegrees, yawDegrees, style);

            var turned = Matrix4x4F.Transpose(Matrix4x4.CreateFromQuaternion<float>(Rotation)).As<double>();
            Standing = pivot + Vector3<double>.TransformNormal(inView, turned) - TravelOffset;
        }

        private static QuaternionF Pitched(QuaternionF rotation, float degrees) =>
            QuaternionF.Multiply(Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(degrees)), rotation);

        private Matrix4x4F HostTurnBack()
        {
            if (Owner.Owner is not { } host)
            {
                return Matrix4x4F.Identity;
            }

            var world = host.Transform.GetWorldPose().Linear.As<float>();
            var turn = Matrix4x4F.Identity;
            turn.Right = Vector3F.Normalize(world.Right);
            turn.Up = Vector3F.Normalize(world.Up);
            turn.Forward = Vector3F.Normalize(world.Forward);
            return Matrix4x4F.Transpose(turn);
        }

        private static Vector3<double> ForwardOf(QuaternionF rotation)
        {
            var view = Matrix4x4.CreateFromQuaternion<float>(rotation);
            return new Vector3<double>(view.M13, view.M23, view.M33);
        }

        private bool HoldsIsometric() => isometricTurned && IsIsometric && TurnsToIsometric() && !turning;

        private static readonly float MaxLevelPitchSine = MathF.Sin(float.DegreesToRadians(89f));
        private const float UprightTolerance = 1e-6f;
        private const float LevelTolerance = 0.01f;
        private const float LeanTolerance = 1e-3f;

        /// <summary>How steep, in degrees, a camera locked behind its subject may look down on it or up at it.</summary>
        public const float MaxOrbitSteepness = 85f;

        // The part of a pitch of `degrees` that keeps a locked orbit within MaxOrbitSteepness: all of it inside, none
        // past it; one already past it may still come back.
        private float OrbitPitch(float degrees)
        {
            var now = OrbitSteepness(Rotation);
            var slope = SteepnessPerPitch(Rotation);
            var after = now + slope * degrees;
            var limited = Math.Clamp(after, Math.Min(now, -MaxOrbitSteepness), Math.Max(now, MaxOrbitSteepness));
            return (limited - now) * slope;
        }

        // Whether pitching up by a degree makes a locked orbit steeper, 1, or less so, -1.
        private static float SteepnessPerPitch(QuaternionF rotation) =>
            OrbitSteepness(Pitched(rotation, 1)) >= OrbitSteepness(rotation) ? 1 : -1;

        // How far, in degrees, a locked orbit's view dips: its rotation is in its subject's axes laid level.
        private static float OrbitSteepness(QuaternionF rotation)
        {
            var forward = Vector3F.Transform(Vector3F.UnitZ, QuaternionF.Conjugate(rotation));
            return float.RadiansToDegrees(MathF.Asin(Math.Clamp(forward.Y, -1f, 1f)));
        }


        /// <inheritdoc />
        public override void RotateRight(float angle)
        {
            if ((Type == CameraType.ThirdPersonFree) || (Type == CameraType.ThirdPersonFreeAlt) ||
                (Type == CameraType.ThirdPersonLocked))
            {
                angle = -angle;
            }

            if (Type == CameraType.Free)
            {
                TurnLevel(angle, 0);
                return;
            }

            if (Type == CameraType.ThirdPersonLocked)
            {
                HoldRest();
                leftAlone = 0;
                returning = false;
                angle = OrbitPitch(angle);
            }

            Rotation = QuaternionF.Multiply(Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(angle)), Rotation);
        }

        /// <inheritdoc />
        public override void RotateUp(float angle)
        {
            // Locked behind its subject, it goes round it level, as a drag turns it.
            if (Type == CameraType.ThirdPersonLocked)
            {
                RotateRelativeXY(0, angle);
            }
            else
            {
                if ((Type == CameraType.ThirdPersonFree) ||
                    (Type == CameraType.ThirdPersonFreeAlt))
                {
                    angle = -angle;
                }

                if (Type == CameraType.ThirdPersonFreeAlt)
                {
                    Rotation = QuaternionF.Multiply(Rotation, Quaternion.CreateFromAxisAngle<float>(HostUpVector, float.DegreesToRadians(angle)));
                }
                else if (Type == CameraType.Free)
                {
                    TurnLevel(0, angle);
                }
                else
                {
                    Rotation =
                       QuaternionF.Multiply(Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitY, float.DegreesToRadians(angle)),
                          Rotation);
                }
            }
        }

        /// <inheritdoc />
        public override void RotateForward(float angle)
        {
            if (Type != CameraType.ThirdPersonLocked && !HoldsIsometric())
            {
                StopLeveling();
                DropVertical();
                Rotation =
                   QuaternionF.Multiply(Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitZ, float.DegreesToRadians(angle)),
                      Rotation);
            }
        }

        /// <inheritdoc />
        public override void SetFreeCamera(WorldPosition position, Vector3<double> lookAt, Vector3<double> up)
        {
            DeleteThirdPersonConfig(); // sets camera type to Free here (inside method)

            LookDirection = lookAt;
            Up = up;
            ViewMatrix = Matrix4x4.CreateLookAtLH<float>(Vector3F.Zero, lookAt.As<float>(), up.As<float>());

            // stub variables for Decompose function
            Vector3F scale, translation;
            QuaternionF decomposedRotation;
            ViewMatrix.Decompose(out scale, out decomposedRotation, out translation);
            Rotation = decomposedRotation;
            // Stood anew, it is held over no planet until one says so again.
            _zenith = null;
            Ground = null;
            Type = CameraType.Free;
        }

        /// <inheritdoc />
        public override void SetFreeCamera()
        {
            DeleteThirdPersonConfig(); // sets camera type to Free here (inside method)
            Type = CameraType.Free;
        }

        /// <inheritdoc />
        public override void SetFreePosition(WorldPosition position)
        {
            if (Type == CameraType.Free)
            {
                Standing = position;
            }
        }

        /// <inheritdoc />
        public override void SetFreeLookAt(WorldPosition lookAt)
        {
            if (Type == CameraType.Free)
            {
                // convert to offset world presentation (float)
                var toLookAt = lookAt - Standing;
                Vector3F up = new Vector3F(ViewMatrix.M12, ViewMatrix.M22, ViewMatrix.M32);

                ViewMatrix = Matrix4x4.CreateLookAtLH<float>(Vector3F.Zero, toLookAt.As<float>(), up);

                // stub variables for Decompose function
                Vector3F scale, translation;
                QuaternionF decomposedRotation;
                ViewMatrix.Decompose(out scale, out decomposedRotation, out translation);
                Rotation = decomposedRotation;
            }
        }

        /// <inheritdoc />
        public override void SetFirstPersonCamera(WorldPosition position, QuaternionF objectRotation, Double faceDistance)
        {
            Type = CameraType.FirstPerson;
            LeavesHost = false;

            Owner.Transform.Position = position;
            Radius = faceDistance;
            Rotation = objectRotation;
        }

        /// <inheritdoc />
        public override void SetFirstPersonPositionRotation(WorldPosition position, QuaternionF objectRotation)
        {
            if (Type == CameraType.FirstPerson)
            {
                Owner.Transform.Position = position;
                Rotation = objectRotation;
            }
        }

        /// <inheritdoc />
        public override void SetThirdPersonCamera(Entity hostObject, Vector3F initialRelRotation, CameraType desiredType,
           WorldPosition? lookAt = null, Double? distanceToObject = null)
        {
            if (!desiredType.IsThirdPerson() || hostObject == Owner)
            {
                return;
            }

            ForgetSubjectCenter();
            if (hostObject != null)
            {
                HostUpVector = EntityRotationMatrix.Up;

                LookPoint = lookAt;
                if (desiredType.IsThirdPerson())
                {
                    if (distanceToObject != null)
                    {
                        Radius = (Double)distanceToObject;
                    }
                    else
                    {
                        // From the CENTER: get out of the body, then stand back far enough for the diameter to
                        // subtend the field of view. Fov is in DEGREES.
                        var measured = hostObject.TryMeasureBounds(out var bounds, Owner);
                        var diameter = measured ? Vector3<double>.Max(bounds.Size) : 0;

                        if (diameter > 0)
                        {
                            Radius = FramingDistance(diameter);
                        }
                        else if (Radius <= 0)
                        {
                            // Nothing measurable to frame - a subject whose bounds have not been built yet. Keep the
                            // distance we already stand at rather than collapsing the orbit onto its center.
                            var localCenter = measured ? bounds.Center : Vector3<double>.Zero;
                            Radius =
                                (WorldPosition - hostObject.Transform.GetWorldPose().Transform(localCenter)).Length();
                        }
                    }
                }

                if (desiredType != CameraType.ThirdPersonLocked)
                {
                    Rotation = SyncRotationWithEntityForwardLH();
                    Rotation *= Quaternion.CreateFromYawPitchRoll<float>(float.DegreesToRadians(initialRelRotation.Y), float.DegreesToRadians(initialRelRotation.X), float.DegreesToRadians(initialRelRotation.Z));
                    //Rotation = QuaternionF.Multiply(QuaternionF.RotationAxis(Vector3F.UnitX, MathHelper.DegreesToRadians(initialRelRotation.X)), Rotation);
                    //Rotation = QuaternionF.Multiply(Rotation, QuaternionF.RotationAxis(HostUpVector, MathHelper.DegreesToRadians(initialRelRotation.Y)));
                    //Rotation = QuaternionF.Multiply(QuaternionF.RotationAxis(Vector3F.UnitZ, MathHelper.DegreesToRadians(initialRelRotation.Z)), Rotation);
                }
                else
                {
                    Rotation = Quaternion.CreateFromAxisAngle<float>(Vector3F.UnitX, float.DegreesToRadians(initialRelRotation.X));
                }
                Type = desiredType;
                LeavesHost = false;
            }
        }

        /// <inheritdoc />
        public override void SetSpecialCamera(Vector3<double> lookAt)
        {
            Type = CameraType.Special;

            LookDirection = lookAt;
        }

        /// <inheritdoc />
        public override void SetRadius(Double radius)
        {
            if (Type != CameraType.Free)
            {
                Radius = radius;
            }
        }

        /// <inheritdoc />
        public override void SetThirdPersonLookAt(WorldPosition lookAt)
        {
            if ((Type == CameraType.ThirdPersonFree) || (Type == CameraType.ThirdPersonFreeAlt))
            {
                LookPoint = lookAt;
            }
        }

        /// <inheritdoc />
        public override void SetThirdPersonLookBackwards(bool lookBackwards)
        {
            if (lookBackwards != IsLookingBackwards)
            {
                if ((Type == CameraType.ThirdPersonFree) ||
                    (Type == CameraType.ThirdPersonFreeAlt))
                {
                    if (Owner != null)
                    {
                        IsLookingBackwards = lookBackwards;

                        if (lookBackwards == true)
                        {
                            FormerRotation = Rotation;

                            Rotation = SyncRotationWithEntityBackwardLH();
                        }
                        else
                        {
                            Rotation = FormerRotation;
                        }
                    }
                    else
                    {
                        IsLookingBackwards = false; // for robustness
                    }
                }
            }
        }

        /// <inheritdoc />
        public override void DeleteThirdPersonConfig()
        {
            if (Type.IsThirdPerson() || Type == CameraType.FirstPerson)
            {
                ViewMatrix.Decompose(out _, out var looking, out _);
                Rotation = looking;
                LeavesHost = Subject != null;
                viewTurnsEntity = true;
            }

            Type = CameraType.Free;
        }
    }
}
