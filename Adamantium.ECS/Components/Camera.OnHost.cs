using Adamantium.Graphics.Core;
using Adamantium.Mathematics;

namespace Adamantium.ECS.Components
{
    public partial class Camera
    {
        private Entity knownHost;
        private WorldPosition hostStood;
        private Quaternion<double> hostTurned;
        private QuaternionF syncedTurn;
        private bool viewTurnsEntity;

        private bool GoesWithHost => Type == CameraType.Free && Owner?.Owner != null;

        private WorldPosition Standing
        {
            get => Owner.Owner == null ? Owner.Transform.Position : Owner.Transform.WorldPosition;
            set => Owner.Transform.Position = Owner.Owner is { } host ? InSpaceOf(host, value) : value;
        }

        /// <summary>Sets the camera free where it hangs: it stays under its host, and goes and turns with it.</summary>
        public void SetFreeOnHost()
        {
            SetFreeCamera();
            LeavesHost = false;
        }

        private static WorldPosition InSpaceOf(Entity host, WorldPosition point)
        {
            var world = host.Transform.GetWorldMatrix();
            var fromHost = point - new WorldPosition(world.TranslationVector);
            world.TranslationVector = Vector3<double>.Zero;
            return new WorldPosition(Vector3<double>.TransformNormal(fromHost, Matrix4x4<double>.Invert(world)));
        }

        private static Quaternion<double> TurnOf(Entity host) =>
            host != null && host.Transform.GetWorldMatrix().DecomposeUniformScale(out _, out var turn, out _)
                ? turn
                : Quaternion<double>.Identity;

        private void TurnEntityAsViewed(Entity host, Quaternion<double> hostTurn, QuaternionF cameraTurn) =>
            Owner.Transform.Rotation = host == null
                ? cameraTurn.As<double>()
                : Quaternion<double>.Normalize(Quaternion<double>.Conjugate(hostTurn) * cameraTurn.As<double>());

        private void FollowEntityTurn()
        {
            var host = Owner.Owner;
            if (host == null)
                LeavesHost = false;

            if (Type == CameraType.Special && entityTurnKnown && host == knownHost)
            {
                var turning = QuaternionF.Conjugate(Rotation);
                if (host == null ? Owner.Transform.Rotation.As<float>() != turning : turning != syncedTurn)
                    TurnEntityAsViewed(host, TurnOf(host), turning);

                knownEntityTurn = Owner.Transform.Rotation;
                syncedTurn = turning;
                return;
            }

            if (Type != CameraType.Free)
            {
                entityTurnKnown = false;
                return;
            }

            var known = entityTurnKnown && host == knownHost;
            var hostTurn = TurnOf(host);
            var stands = host?.Transform.WorldPosition ?? WorldPosition.Zero;
            var entityTurn = Owner.Transform.Rotation;
            var turnedByOthers = !viewTurnsEntity
                && (known ? entityTurn != knownEntityTurn : !Same(entityTurn.As<float>(), QuaternionF.Identity));
            var turnedItself = viewTurnsEntity || !known || QuaternionF.Conjugate(Rotation) != syncedTurn;
            // In the world it stands and looks by its host: what it remembers of the world goes as the host went.
            var inWorld = host == null ? entityTurn : Quaternion<double>.Normalize(hostTurn * entityTurn);
            if (known && host != null && (hostTurn != hostTurned || stands != hostStood))
            {
                CarryAlong(Owner, hostStood, stands, hostTurn * Quaternion<double>.Conjugate(hostTurned));
                if (!turnedItself)
                    Rotation = QuaternionF.Conjugate(inWorld.As<float>());
            }

            // The camera turns in float: the entity's double turn is the camera's if it rounds to it.
            var cameraTurn = QuaternionF.Conjugate(Rotation);
            if (turnedByOthers)
            {
                Rotation = QuaternionF.Conjugate(inWorld.As<float>());
            }
            else if (host == null ? entityTurn.As<float>() != cameraTurn : turnedItself)
            {
                TurnEntityAsViewed(host, hostTurn, cameraTurn);
            }

            viewTurnsEntity = false;
            knownEntityTurn = Owner.Transform.Rotation;
            entityTurnKnown = true;
            knownHost = host;
            hostTurned = hostTurn;
            hostStood = stands;
            syncedTurn = QuaternionF.Conjugate(Rotation);
        }
    }
}
