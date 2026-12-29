using System;
using System.Collections.Generic;
using Adamantium.Mathematics;
using Adamantium.MVVM;

namespace Adamantium.ECS.Components
{
    [ViewModel]
    public sealed partial class Transform : ActivatableComponent
    {
        public Transform()
        {
            InitialPosition = WorldPosition.Zero;
            Position = WorldPosition.Zero;
            Rotation = Quaternion<double>.Identity;
            PivotRotation = Quaternion<double>.Identity;
            baseScale = Vector3F.One;
            scaleFactor = Vector3F.One;
            TransformData = new Dictionary<CameraBase, TransformMetaData>();
        }

        [Bindable] private WorldPosition initialPosition;
        [Bindable] private WorldPosition position;
        // Turns in double: a parent's turn moves what stands far out on it - a planet's ground, spinning - by the turn's
        // rounding times how far out it stands, 0.5 m a frame on the Earth's in float.
        [Bindable, Affects(nameof(Angles))] private Quaternion<double> rotation;
        [Bindable, Affects(nameof(Scale))] private Vector3F baseScale;
        [Bindable, Affects(nameof(Scale))] private Vector3F scaleFactor;
        private Vector3<double> pivot;
        [Bindable] private Quaternion<double> pivotRotation;

        private readonly Dictionary<CameraBase, TransformMetaData> TransformData;

        public Vector3F GetRelativePosition(WorldPosition origin) => WorldPosition.OffsetFrom(origin);

        /// <summary>Where this entity is IN THE WORLD: its own position composed through its parents. <see cref="Position"/>
        /// is relative to the parent, so for anything below a root the two differ. A root's is exact however far out;
        /// a child's way from its parent is taken in double.</summary>
        public WorldPosition WorldPosition => GetWorldPose().Position;

        public void RemoveMetadata(CameraBase camera)
        {
            if (TransformData.ContainsKey(camera))
            {
                TransformData.Remove(camera);
            }
        }

        /// <summary>Marks the world matrix held for every camera as no longer computed, so a camera not looked through
        /// when the entity moved computes it again once it is.</summary>
        public void ForgetComputedMetadata()
        {
            foreach (var metadata in TransformData.Values)
            {
                metadata.Computed = false;
            }
        }

        public TransformMetaData GetMetadata(CameraBase camera)
        {
            TransformMetaData metaData;
            TransformData.TryGetValue(camera, out metaData);
            if (metaData == null)
            {
                metaData = TransformMetaData.New();
                metaData.Camera = camera;
                TransformData.Add(camera, metaData);
            }
            return metaData;
        }

        public void SetMetadata(CameraBase camera, TransformMetaData metadata)
        {
            //Make sure metadata contains correct camera instance
            metadata.Camera = camera;
            if (TransformData.ContainsKey(camera))
            {
                TransformData[camera] = metadata;
            }
            else
            {
                TransformData.Add(camera, metadata);
            }
        }

        public void SetEnableForCamera(CameraBase camera, bool enabled)
        {
            GetMetadata(camera).Enabled = enabled;
        }

        /// <summary>The point this entity turns and scales about, in its parent's space. Moving it leaves the entity in place.</summary>
        public WorldPosition Pivot
        {
            get => Position + pivot;
            set
            {
                var shift = (value - Pivot).As<float>();
                var inverse = Matrix4x4F.Invert(GetLocalMatrixF());
                ShiftPivot(inverse == Matrix4x4F.Zero ? shift : Vector3F.TransformNormal(shift, inverse));
            }
        }

        /// <summary>How it places its entity, as one value. Set, it puts back exactly what was taken, the pivot with it -
        /// unlike setting <see cref="Pivot"/>, which keeps the entity where it stands.</summary>
        public TransformState State
        {
            get => new(Position, Rotation, ScaleFactor, pivot, PivotRotation);
            set
            {
                pivot = value.PivotOffset;
                Position = value.Position;
                Rotation = value.Rotation;
                ScaleFactor = value.ScaleFactor;
                PivotRotation = value.PivotRotation;
                IsWorldDirty = true;
                RaisePropertyChanged(nameof(Pivot));
            }
        }

        private void ShiftPivot(Vector3F offset)
        {
            if (offset == Vector3F.Zero)
            {
                return;
            }

            var drift = Vector3F.TransformNormal(offset, GetLocalMatrixF()) - offset;
            pivot += offset.As<double>();
            Position += drift.As<double>();
            IsWorldDirty = true;
            RaisePropertyChanged(nameof(Pivot));
        }

        // Every input of the world matrix marks it to be computed again.
        partial void OnPivotRotationChanged(Quaternion<double> value) => Turn(Owner);

        partial void OnPositionChanged(WorldPosition value) => IsWorldDirty = true;

        partial void OnRotationChanged(Quaternion<double> value) => Turn(Owner?.Owner);

        partial void OnBaseScaleChanged(Vector3F value) => Rescale();

        partial void OnScaleFactorChanged(Vector3F value) => Rescale();

        // A scale changes the size of all under the entity: its world, and the weight of its bodies.
        private void Rescale()
        {
            IsWorldDirty = true;
            RigidBody.ReweighAround(Owner);
        }

        // A turn changes the sizes along their axes only of what a scale after it stretches unevenly: a rotation comes
        // after the entity's own scale, so only those above count; a pivot's turn comes before it too. A body the physics
        // turns every frame stands under an even scale, and weighs nothing anew.
        private void Turn(Entity firstScaledAfter)
        {
            IsWorldDirty = true;
            for (var at = firstScaledAfter; at != null; at = at.Owner)
            {
                if (at.Transform is { } transform && !Vector3.IsEven(transform.Scale))
                {
                    RigidBody.ReweighAround(Owner);
                    return;
                }
            }
        }

        public Vector3F Scale => baseScale * scaleFactor;

        private TypedAngles<double> angles;

        /// <summary><see cref="Rotation"/> in degrees about X, Y and Z (pitch, yaw, roll), as people type a turn. The angles
        /// set are given back as they were, 200 staying 200, until something else turns the entity.</summary>
        public Vector3F Angles
        {
            get => angles.Read(rotation);
            set => Rotation = angles.Take(value);
        }

        /// <summary>Set by the world-matrix input setters (position/rotation/scale/pivot). TransformService recomputes the
        /// cached world matrix only for entities whose flag is set (or whose camera/parent moved), so a static subtree
        /// costs nothing. Starts true so the first frame computes.</summary>
        public bool IsWorldDirty { get; set; } = true;

        public void Move(Vector3<double> direction, Double distance)
        {
            lock (this)
            {
                var distanceVector = Vector3<double>.Multiply(direction, distance);
                if (IsEnabled)
                {
                    Position = new WorldPosition(distanceVector);
                }
            }
        }

        public void Move(Vector3<double> direction, Vector3<double> distance)
        {
            lock (this)
            {
                var distanceVector = Vector3<double>.Multiply(direction, distance);
                if (IsEnabled)
                {
                    Position = new WorldPosition(distanceVector);
                }
            }
        }

        public void Translate(Vector3<double> direction, Double distance)
        {
            lock (this)
            {
                var distanceVector = Vector3<double>.Multiply(direction, distance);
                if (IsEnabled)
                {
                    Position += distanceVector;
                }
            }
        }

        public void TranslateRight(Double distance)
        {
            lock (this)
            {
                var distanceVector = Vector3<double>.Multiply(GetRotationMatrix().Right, distance);
                if (IsEnabled)
                {
                    Position += distanceVector;
                }
            }
        }

        public void TranslateUp(Double distance)
        {
            lock (this)
            {
                var distanceVector = Vector3<double>.Multiply(GetRotationMatrix().Up, distance);
                if (IsEnabled)
                {
                    Position += distanceVector;
                }
            }
        }

        public void TranslateForward(Double distance)
        {
            lock (this)
            {
                var distanceVector = Vector3<double>.Multiply(GetRotationMatrix().Forward, distance);
                if (IsEnabled)
                {
                    Position += distanceVector;
                }
            }
        }

        public void Translate(Vector3<double> direction, Vector3<double> distance)
        {
            lock (this)
            {
                var distanceVector = Vector3<double>.Multiply(direction, distance);
                if (IsEnabled)
                {
                    Position += distanceVector;
                }
            }
        }

        public void TranslatePivot(Vector3<double> direction, Double distance)
        {
            lock (this)
            {
                var distanceVector = Vector3<double>.Multiply(direction, distance);
                if (IsEnabled)
                {
                    Pivot += distanceVector;
                }
            }
        }

        public void TranslatePivot(Vector3<double> direction, Vector3<double> distance)
        {
            lock (this)
            {
                var distanceVector = Vector3<double>.Multiply(direction, distance);
                if (IsEnabled)
                {
                    Pivot += distanceVector;
                }
            }
        }

        private static double EnsureAngle(double angle, RotationUnits units)
        {
            if (units == RotationUnits.Degrees)
            {
                angle = double.DegreesToRadians(angle);
            }
            return angle;
        }

        public Matrix4x4F GetRotationMatrixF()
        {
            return Matrix4x4.CreateFromQuaternion<float>(Rotation.As<float>());
        }

        public Matrix4x4F GetPivotRotationMatrixF()
        {
            return Matrix4x4.CreateFromQuaternion<float>(PivotRotation.As<float>());
        }

        public Matrix4x4<double> GetRotationMatrix()
        {
            return Matrix4x4.CreateFromQuaternion<double>(Rotation);
        }

        public Matrix4x4<double> GetPivotRotationMatrix()
        {
            return Matrix4x4.CreateFromQuaternion<double>(PivotRotation);
        }

        public void ResetPosition()
        {
            if (IsEnabled)
            {
                Position = InitialPosition;
            }
        }

        public void ResetScale()
        {
            if (IsEnabled)
            {
                ScaleFactor = Vector3F.One;
            }
        }

        public void ResetRotation()
        {
            if (IsEnabled)
            {
                Rotation = Quaternion<double>.Identity;
            }
        }

        public void ResetPivotPosition()
        {
            if (IsEnabled)
            {
                ShiftPivot(-pivot.As<float>());
            }
        }

        public void ResetPivotRotation()
        {
            if (IsEnabled)
            {
                PivotRotation = Quaternion<double>.Identity;
            }
        }

        public void Rotate(Vector3F axis, double angle, RotationUnits units = RotationUnits.Radians)
        {
            angle = EnsureAngle(angle, units);
            if (IsEnabled)
            {
                Rotation = Quaternion<double>.Multiply(Quaternion.CreateFromAxisAngle<double>(axis.As<double>(), angle), Rotation);
            }
        }

        public void RotateRight(double angle, RotationUnits units = RotationUnits.Radians)
        {
            angle = EnsureAngle(angle, units);
            if (IsEnabled)
            {
                Rotation = Quaternion<double>.Multiply(Quaternion.CreateFromAxisAngle<double>(GetRotationMatrix().Right, angle), Rotation);
            }
        }

        public void RotateUp(double angle, RotationUnits units = RotationUnits.Radians)
        {
            angle = EnsureAngle(angle, units);
            if (IsEnabled)
            {
                Rotation = Quaternion<double>.Multiply(Quaternion.CreateFromAxisAngle<double>(GetRotationMatrix().Up, angle), Rotation);
            }
        }

        public void RotateForward(double angle, RotationUnits units = RotationUnits.Radians)
        {
            angle = EnsureAngle(angle, units);
            if (IsEnabled)
            {
                Rotation = Quaternion<double>.Multiply(Quaternion.CreateFromAxisAngle<double>(GetRotationMatrix().Forward, angle), Rotation);
            }
        }

        public void RotatePivot(Vector3F axis, double angle, RotationUnits units = RotationUnits.Radians)
        {
            angle = EnsureAngle(angle, units);
            if (IsEnabled)
            {
                PivotRotation = Quaternion<double>.Multiply(Quaternion.CreateFromAxisAngle<double>(axis.As<double>(), angle), PivotRotation);
            }
        }

        public void RotatePivotRight(double angle, RotationUnits units = RotationUnits.Radians)
        {
            angle = EnsureAngle(angle, units);
            if (IsEnabled)
            {
                PivotRotation = Quaternion<double>.Multiply(Quaternion.CreateFromAxisAngle<double>(GetPivotRotationMatrix().Right, angle), PivotRotation);
            }
        }

        public void RotatePivotUp(double angle, RotationUnits units = RotationUnits.Radians)
        {
            angle = EnsureAngle(angle, units);
            if (IsEnabled)
            {
                PivotRotation = Quaternion<double>.Multiply(Quaternion.CreateFromAxisAngle<double>(GetPivotRotationMatrix().Up, angle), PivotRotation);
            }
        }

        public void RotatePivotForward(double angle, RotationUnits units = RotationUnits.Radians)
        {
            angle = EnsureAngle(angle, units);
            if (IsEnabled)
            {
                PivotRotation = Quaternion<double>.Multiply(Quaternion.CreateFromAxisAngle<double>(GetPivotRotationMatrix().Forward, angle), PivotRotation);
            }
        }

        ///<summary>
        ///Sync entity orientation with camera forward axis for left handed coordinate system
        ///</summary>
        public void SyncOrientationWithCameraForwardLH(CameraBase camera)
        {
            var rotMatr = camera.RotationMatrix;
            var quat = Quaternion.CreateLookToLH<float>(rotMatr.Forward, rotMatr.Up);
            Owner.Transform.Rotation = quat.As<double>();
        }

        ///<summary>
        ///Sync entity orientation with camera backward axis for left handed coordinate system
        ///</summary>
        public void SyncOrientationWithCameraBackwardLH(CameraBase camera)
        {
            var rotMatr = camera.RotationMatrix;
            var quat = Quaternion.CreateLookToLH<float>(rotMatr.Backward, rotMatr.Up);
            Owner.Transform.Rotation = quat.As<double>();
        }

        public void SetScaleFactor(float factor)
        {
            SetScaleFactor(new Vector3F(factor));
        }

        public void SetScaleFactor(Vector3F factor)
        {
            if (IsEnabled)
            {
                ScaleFactor = factor;
            }
        }

        public void SetBaseScale(Vector3F scale)
        {
            if (IsEnabled)
            {
                BaseScale = scale;
            }
        }

        public void SetBaseScale(float scale)
        {
            SetBaseScale(new Vector3F(scale));
        }

        public void DivideScale(float scale)
        {
            DivideScale(new Vector3F(scale));
        }


        public void DivideScale(Vector3F scale)
        {
            if (IsEnabled)
            {
                ScaleFactor /= scale;
            }
        }

        public void MultiplyScale(float scale)
        {
            MultiplyScale(new Vector3F(scale));
        }

        public void MultiplyScale(Vector3F scale)
        {
            if (IsEnabled)
            {
                ScaleFactor *= scale;
            }
        }

        /// <summary>Stands the entity in its parent as a model's node is posed - an animation's key, say: scaled by
        /// <paramref name="baseScale"/> (the user's <see cref="ScaleFactor"/> on top) and turned about its own origin, then
        /// moved to <paramref name="position"/>. Its pivot stays where it is on it, and only moves the position stored.</summary>
        public void SetPose(WorldPosition position, Quaternion<double> rotation, Vector3F baseScale)
        {
            Rotation = rotation;
            BaseScale = baseScale;
            var aboutPivot = Matrix4x4.CreateTransformation(pivot, pivotRotation, Scale.As<double>(), pivot, this.rotation,
                Vector3<double>.Zero);
            Position = position - aboutPivot.TranslationVector;
        }

        /// <summary>Where this entity stands in its parent: scaled and turned about its pivot, then moved to its position.</summary>
        public Matrix4x4F GetLocalMatrixF() => ComposeLocalMatrix(Position.ToVector().As<float>());

        /// <summary>As <see cref="GetLocalMatrixF"/>, in double: the position as a double holds it.</summary>
        public Matrix4x4<double> GetLocalMatrix() => ComposeLocalMatrix(Position.ToVector());

        // Scaled and turned about the pivot, then moved by the way given: one formula for either precision.
        private Matrix4x4<T> ComposeLocalMatrix<T>(Vector3<T> way)
            where T : unmanaged, System.Numerics.IFloatingPointIeee754<T>
        {
            var center = pivot.As<T>();
            return Matrix4x4.CreateTransformation(center, pivotRotation.As<T>(), Scale.As<T>(),
                center, rotation.As<T>(), way);
        }

        // Where it stands under a parent that stands as given; null for a root, whose position is the world's own,
        // exact.
        private WorldPose PoseUnder(WorldPose? parent)
        {
            if (parent is { } placed)
            {
                return placed.Place(GetLocalMatrix());
            }

            // Turned and scaled about its pivot where it stands: the pivot's own small way, then its exact position.
            var turned = ComposeLocalMatrix(Vector3<double>.Zero);
            return new WorldPose(Position + turned.TranslationVector, turned);
        }

        /// <summary>
        /// Rewrites this entity's position, rotation and scale for <paramref name="newOwner"/> - null for none - so that
        /// it stays where it stands in the world once it hangs there; called before the owner changes. The turn and even
        /// scale between the two owners join the entity's own, its shape - pivot, uneven or mirrored scale - intact; an
        /// uneven scale between them is taken as its mean. False, and the transform untouched, when no transform could
        /// keep it: between owners one of which is flattened or mirrored against the other.
        /// </summary>
        public bool StayInWorldUnder(Entity newOwner)
        {
            var oldParent = Owner?.Owner?.Transform.GetWorldPose() ?? WorldPose.Identity;
            var newParent = newOwner?.Transform.GetWorldPose() ?? WorldPose.Identity;
            if (oldParent == newParent)
            {
                return true;
            }

            // The turn and scale between them about the new owner's origin, in double; where it stands, exactly.
            var origin = newParent.Position;
            var between = oldParent.RelativeTo(origin) * Matrix4x4<double>.Invert(newParent.RelativeTo(origin));
            if (between.Determinant() <= 1e-12 || !between.Decompose(out var scale, out var turn, out _))
            {
                return false;
            }

            var standing = GetWorldPose().Position;
            Rotation = Quaternion<double>.Multiply(turn, Rotation);
            ScaleFactor *= (float)((scale.X + scale.Y + scale.Z) / 3);
            var pivot = ComposeLocalMatrix(Vector3<double>.Zero).TranslationVector;
            Position = newOwner == null
                ? standing - pivot
                : new WorldPosition(newParent.ToLocal(standing) - pivot);
            return true;
        }

        /// <summary>Where this entity stands in the world against <paramref name="origin"/>, made float once the way
        /// from it is taken in double: the frame a test between things near each other wants.</summary>
        public Matrix4x4F GetWorldMatrixF(WorldPosition origin) => GetWorldPose().RelativeTo(origin).As<float>();

        /// <summary>Where this entity stands in the world as the transforms were worked out for <paramref name="camera"/>
        /// this frame - a lookup, where <see cref="GetWorldPose()"/> composes every parent afresh; worked out afresh
        /// while there is nothing for the camera yet, or for the camera's own entity, which its walk passes by.</summary>
        public WorldPose GetWorldPose(CameraBase camera) =>
            camera != null && TransformData.TryGetValue(camera, out var metadata) && metadata.Computed
                ? metadata.World
                : GetWorldPose();

        /// <summary>Where this entity stands in the world, through its parents, and how it is turned and scaled there:
        /// a root's origin exact however far out, a child's way from its parent taken in double.</summary>
        public WorldPose GetWorldPose() => PoseUnder(Owner?.Owner?.Transform?.GetWorldPose());

        public Matrix4x4F CalculateFinalTransform(CameraBase camera, WorldPose? parentWorld) =>
            CalculateFinalTransform(camera, parentWorld, camera.WorldPosition);

        /// <summary>As <see cref="CalculateFinalTransform(CameraBase, WorldPose?)"/>, with the camera's world position
        /// worked out once for the frame's walk.</summary>
        /// <param name="camera">The camera it is drawn for.</param>
        /// <param name="parentWorld">Where its parent stands, worked out already by this frame's top-down walk; null
        /// for a root.</param>
        /// <param name="cameraWorld">Where the camera stands.</param>
        public Matrix4x4F CalculateFinalTransform(CameraBase camera, WorldPose? parentWorld, WorldPosition cameraWorld)
        {
            var world = PoseUnder(parentWorld);

            // Drawn against the camera, the view turning only: the way from the camera is taken exactly, and only that
            // small way goes to float - so the entity stands as exactly far out as near the origin.
            var renderWorld = world.RelativeTo(cameraWorld);

            var metadata = GetMetadata(camera);
            metadata.World = world;
            metadata.RelativeWorld = renderWorld;
            metadata.RelativePosition = renderWorld.TranslationVector.As<float>();
            metadata.Pivot = pivot.As<float>();
            metadata.WorldMatrixF = renderWorld.As<float>();
            metadata.Rotation = Rotation.As<float>();
            metadata.Scale = Scale;
            // Record the inputs so TransformService can skip this (camera, node) next frame if none of them changed.
            metadata.LastCameraPosition = cameraWorld;
            metadata.Computed = true;
            return metadata.WorldMatrixF;
        }

        public override void CloneValues(IComponent component)
        {
            if (component is Transform transform)
            {
                transform.angles = angles;
                transform.Rotation = Rotation;
                transform.BaseScale = BaseScale;
                transform.ScaleFactor = ScaleFactor;
                transform.InitialPosition = InitialPosition;
                transform.Position = Position;
                transform.pivot = pivot;
                transform.IsWorldDirty = true;
                transform.PivotRotation = PivotRotation;
                transform.IsEnabled = IsEnabled;
            }
        }
    }
}
