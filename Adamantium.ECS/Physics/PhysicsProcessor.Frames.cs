using System;
using System.Collections.Generic;
using Adamantium.DarkMatter;
using Adamantium.ECS.Components;
using Adamantium.Mathematics;
using Serilog;

namespace Adamantium.ECS.Physics;

// Frames of reference: each gravity source of the scene is one, and what is in its reach stands in it by where it is
// from the source, so the source's own motion never moves it there. What hangs under the source stands in it by the
// transforms between them alone: nothing of how far out in the world they are enters.
public partial class PhysicsProcessor
{
    // A body in a frame leaves it a little past where another would enter, and goes over to a pull this much stronger:
    // one near the border does not go back and forth.
    private const double LeavingShare = 1.1;

    private readonly List<PhysicsFrameLink> _frames = [];
    private readonly List<PhysicsBodyLink> _crossing = [];
    private readonly HashSet<UInt128> _toldOfUnevenSource = [];
    // Whether a frame came, went, moved or was changed since the look before.
    private bool _framesChanged;
    // Whether the entities went with a frame that moved, since that look.
    private bool _framesCarried;

    internal bool IsGroundReady
    {
        get
        {
            foreach (var ground in _scene.Components.Of<IMadeGround>())
            {
                if (ground is { IsEnabled: true, IsGroundReady: false })
                    return false;
            }

            return true;
        }
    }

    internal bool TryFindFrame(Entity source, out ReferenceFrame frame)
    {
        var link = FindFrameOf(source);
        frame = link?.Frame ?? ReferenceFrame.World;
        return link != null;
    }

    private void FollowFrames()
    {
        _framesChanged = _framesCarried;
        _framesCarried = false;
        foreach (var source in _scene.Components.Of<IGravitySource>())
        {
            if (source.IsEnabled)
                FollowFrame(source);
        }

        for (var index = _frames.Count - 1; index >= 0; index--)
        {
            if (_frames[index].SeenInLook != _lookNumber)
                TakeOut(_frames[index]);
        }
    }

    private void FollowFrame(IGravitySource source)
    {
        var entity = source.Owner;
        var link = FindFrameOf(entity);
        // A second source on one entity is passed over.
        if (link?.SeenInLook == _lookNumber)
            return;

        var world = entity.Transform.GetWorldMatrix();
        if (!(source.SurfaceRadius > 0) || !IsTurnAndEvenScale(world)
            || !world.DecomposeUniformScale(out var scale, out var rotation, out var translation))
        {
            if (_toldOfUnevenSource.Add(entity.Uid))
                Log.Logger.Warning("{Entity} has no size, or is flattened, mirrored, skewed or stretched unevenly; it "
                                   + "pulls nothing", entity.Name);

            return;
        }

        var gravity = GravityField.TowardOrigin(source.SurfaceGravity, source.SurfaceRadius * scale);
        var position = new WorldPosition(translation);
        var reach = source.GravityReach * scale;
        var isNew = link == null;
        if (link != null && link.Source != source)
        {
            TakeOut(link);
            isNew = true;
        }

        if (isNew)
        {
            link = new PhysicsFrameLink(source, entity) { Frame = _simulation.AddFrame(gravity, position, rotation) };
            _frames.Add(link);
        }
        else if (link.Gravity != gravity)
        {
            _simulation.SetGravity(link.Frame, gravity);
        }

        link.SeenInLook = _lookNumber;
        var isMoved = isNew || link.Position != position || link.Rotation != rotation;
        _framesChanged |= isMoved || link.Reach != reach || link.Gravity != gravity;
        link.Gravity = gravity;
        link.Reach = reach;
        link.Scale = Matrix4x4.CreateScale(new Vector3<double>(scale));
        if (!isMoved)
            return;

        link.Stand(position, rotation);
        if (isNew)
            link.FromWorldAsPlaced = link.FromWorld;
        else
            _simulation.MoveFrame(link.Frame, position, rotation);
    }

    /// <summary>The entities stood by their frames where those are now, as the steps left them in them: a source moved
    /// ahead of the physics leaves none behind for the rest of the frame.</summary>
    internal void CarryEntities()
    {
        var isMoved = false;
        foreach (var frame in _frames)
        {
            isMoved |= MoveAhead(frame);
        }

        if (!isMoved)
            return;

        _framesCarried = true;
        foreach (var link in _movers)
        {
            if (!link.IsGone && link.Frame != null && !IsCarriedByAnother(link))
                CarryEntity(link);
        }

        foreach (var frame in _frames)
        {
            frame.FromWorldAsPlaced = frame.FromWorld;
        }
    }

    private bool MoveAhead(PhysicsFrameLink frame)
    {
        var world = frame.Entity.Transform.GetWorldMatrix();
        if (!IsTurnAndEvenScale(world) || !world.DecomposeUniformScale(out _, out var rotation, out var translation))
            return false;

        var position = new WorldPosition(translation);
        if (frame.Position == position && frame.Rotation == rotation)
            return false;

        frame.Stand(position, rotation);
        _simulation.MoveFrame(frame.Frame, position, rotation);
        return true;
    }

    private bool IsCarriedByAnother(PhysicsBodyLink link)
    {
        for (var above = link.Entity.Owner; above != null; above = above.Owner)
        {
            if (above == link.Frame.Entity || _keys.TryGetValue(above, out var key)
                && _links[key].Kind != BodyKind.Static)
                return true;
        }

        return false;
    }

    // One set by hand since goes along from where it was set, and is still seen as set by hand.
    private void CarryEntity(PhysicsBodyLink link)
    {
        var parentWorld = StandInFrame(link.Entity.Owner, link.Frame, true);
        if (!IsTurnAndEvenScale(parentWorld))
            return;

        var transform = link.Entity.Transform;
        var (written, turned) = (link.WrittenPosition, link.WrittenRotation);
        var isSetByHand = transform.Position != written || transform.Rotation != turned;
        var pose = link.PlacedPose;
        if (isSetByHand)
        {
            var stood = StandInFrame(link.Entity, link.Frame, false);
            if (!TurnAndScaleOf(stood).Decompose(out _, out QuaternionF rotation, out _))
                return;

            pose = new Pose(new WorldPosition(stood.TranslationVector), rotation);
        }

        link.ParentWorld = parentWorld;
        PlaceEntity(link, true, parentWorld, pose);
        if (isSetByHand)
            (link.WrittenPosition, link.WrittenRotation) = (written, turned);
    }

    // Its bodies are the world's, where they stand; those that do not move are laid out anew there.
    private void TakeOut(PhysicsFrameLink frame)
    {
        _frames.Remove(frame);
        _framesChanged = true;
        _simulation.RemoveFrame(frame.Frame);
        foreach (var link in _links)
        {
            if (link?.Frame != frame)
                continue;

            link.Frame = null;
            link.MustPlace = true;
            if (link.Kind == BodyKind.Static)
                link.Parts.MarkStale();
        }
    }

    // A body that does not move stands where its entity does: in the frame it hangs under, else in the one it is in
    // reach of, there only as long as that one stands still.
    private bool MustFollowFrame(PhysicsBodyLink link) =>
        _framesChanged && link.Kind == BodyKind.Static
                       && (FindFrameFor(link.Entity, BodyKind.Static) is var frame && frame != link.Frame
                           || frame != null && !HangsUnder(link.Entity, frame.Entity));

    private PhysicsFrameLink FindFrameFor(Entity entity, BodyKind kind)
    {
        if (_frames.Count == 0)
            return null;

        if (kind == BodyKind.Static)
        {
            for (var at = entity; at != null; at = at.Owner)
            {
                if (FindFrameOf(at) is { } above)
                    return above;
            }
        }

        PhysicsFrameLink nearest = null;
        var strongest = -1f;
        foreach (var frame in _frames)
        {
            if (frame.Entity == entity)
                continue;

            var place = new WorldPosition(StandInFrame(entity, frame, kind == BodyKind.Static).TranslationVector);
            var pull = frame.Gravity.PullAt(place).Length();
            if (place.ToVector().Length() > frame.Reach || pull <= strongest)
                continue;

            nearest = frame;
            strongest = pull;
        }

        return nearest;
    }

    // Each body that moves goes over to the frame that pulls it most where it is now, what joints hold to it with it.
    private void CrossFrames()
    {
        if (_frames.Count == 0)
            return;

        foreach (var link in _movers)
        {
            var pose = _simulation.InterpolatedPoseInFrameOf(link.Id);
            var pulling = FindPulling(link, pose.Position);
            if (pulling != link.Frame)
                Cross(link, pulling);
        }
    }

    private PhysicsFrameLink FindPulling(PhysicsBodyLink link, WorldPosition place)
    {
        PhysicsFrameLink pulling = null;
        var strongest = -1.0;
        foreach (var frame in _frames)
        {
            if (frame.Entity == link.Entity)
                continue;

            var isOwn = frame == link.Frame;
            var there = isOwn ? place : CarryInto(frame, link.Frame, place);
            var share = isOwn ? LeavingShare : 1;
            var pull = frame.Gravity.PullAt(there).Length() * share;
            if (there.ToVector().Length() > frame.Reach * share || pull <= strongest)
                continue;

            pulling = frame;
            strongest = pull;
        }

        return pulling;
    }

    private void Cross(PhysicsBodyLink first, PhysicsFrameLink frame)
    {
        _crossing.Clear();
        _crossing.Add(first);
        for (var index = 0; index < _crossing.Count; index++)
        {
            var link = _crossing[index];
            var pose = _simulation.InterpolatedPoseInFrameOf(link.Id);
            var turn = Quaternion<double>.Conjugate(TurnOf(frame)) * TurnOf(link.Frame);
            _simulation.SetPose(link.Id, frame?.Frame ?? ReferenceFrame.World,
                new Pose(CarryInto(frame, link.Frame, pose.Position), (turn * pose.Rotation.As<double>()).As<float>()));
            link.Frame = frame;
            link.MustPlace = true;
            AddJoined(link, frame);
        }
    }

    private void AddJoined(PhysicsBodyLink link, PhysicsFrameLink frame)
    {
        foreach (var joint in _jointLinks.Values)
        {
            if (joint.Sent is not { } sent || sent.Connected.IsNone
                || sent.Owner != link.Id && sent.Connected != link.Id)
                continue;

            var other = sent.Owner == link.Id ? sent.Connected : sent.Owner;
            if (_simulation.Contains(other) && _simulation.DataOf(other) is Entity entity
                && _keys.TryGetValue(entity, out var key) && _links[key] is var joined
                && joined.Kind != BodyKind.Static && joined.Frame != frame && !_crossing.Contains(joined))
                _crossing.Add(joined);
        }
    }

    // Where a point of one frame is in another; null for the world.
    private static WorldPosition CarryInto(PhysicsFrameLink frame, PhysicsFrameLink from, WorldPosition point)
    {
        if (from != null)
            point = from.Position + Vector3<double>.Transform(point.ToVector(), from.Rotation);

        return frame == null
            ? point
            : new WorldPosition(Vector3<double>.Transform(point - frame.Position,
                Quaternion<double>.Conjugate(frame.Rotation)));
    }

    private static Quaternion<double> TurnOf(PhysicsFrameLink frame) => frame?.Rotation ?? Quaternion<double>.Identity;

    // How the entity - null for none - stands in the frame, null for the world: as the frame stands now, or as it stood
    // when the entities were last stood, which is where one set by hand since was set.
    private static Matrix4x4<double> StandInFrame(Entity entity, PhysicsFrameLink frame, bool now)
    {
        if (frame == null)
            return entity?.Transform.GetWorldMatrix() ?? Matrix4x4<double>.Identity;

        var stands = Matrix4x4<double>.Identity;
        for (var at = entity; at != null; at = at.Owner)
        {
            if (at == frame.Entity)
                return stands * frame.Scale;

            stands *= at.Transform.GetLocalMatrix();
        }

        return stands * (now ? frame.FromWorld : frame.FromWorldAsPlaced);
    }

    private static bool HangsUnder(Entity entity, Entity above)
    {
        for (var at = entity; at != null; at = at.Owner)
        {
            if (at == above)
                return true;
        }

        return false;
    }

    private PhysicsFrameLink FindFrameOf(Entity entity)
    {
        foreach (var frame in _frames)
        {
            if (frame.Entity == entity)
                return frame;
        }

        return null;
    }

    private void ForgetFrames()
    {
        _frames.Clear();
        _crossing.Clear();
        _toldOfUnevenSource.Clear();
    }
}
