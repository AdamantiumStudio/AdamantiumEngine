using System;
using System.Collections.Generic;
using Adamantium.DarkMatter.Simulation;

namespace Adamantium.DarkMatter;

// Frames of reference: the core knows each one's gravity and its bodies by its own axes; where it stands in the world
// is known here alone, where what callers ask and read is carried between the two.
public sealed partial class PhysicsSimulation
{
    private readonly List<SimulatedFrame> _frames = [new(0)];

    /// <summary>Adds a frame of reference standing at <paramref name="position"/> in the world, turned by
    /// <paramref name="rotation"/>, whose bodies <paramref name="gravity"/> pulls.</summary>
    public ReferenceFrame AddFrame(in GravityField gravity, WorldPosition position, Quaternion<double> rotation)
    {
        ThrowIfDisposed();
        RequireFrameTurn(rotation);
        RequireFinite(position, nameof(position));
        var frame = new SimulatedFrame(_frames.Count);
        frame.Move(position, rotation);
        _frames.Add(frame);
        AskGravity(frame, gravity);
        return new ReferenceFrame(frame.Index);
    }

    /// <summary>Has <paramref name="frame"/> stand at <paramref name="position"/> in the world, turned by
    /// <paramref name="rotation"/>, from now on. Its bodies go with it, feeling nothing of its motion.</summary>
    public void MoveFrame(ReferenceFrame frame, WorldPosition position, Quaternion<double> rotation)
    {
        RequireFrameTurn(rotation);
        RequireFinite(position, nameof(position));
        FindOwnFrame(frame).Move(position, rotation);
    }

    /// <summary>Has <paramref name="gravity"/> pull the bodies of <paramref name="frame"/> from the next step on.
    /// </summary>
    public void SetGravity(ReferenceFrame frame, in GravityField gravity) => AskGravity(FindOwnFrame(frame), gravity);

    /// <summary>Takes <paramref name="frame"/> out, its bodies left in the world where they stand.</summary>
    public void RemoveFrame(ReferenceFrame frame)
    {
        var record = FindOwnFrame(frame);
        foreach (var body in Bodies)
        {
            var bodyRecord = _bodySlots[body.Index];
            if (bodyRecord.FrameAsked != record || bodyRecord.Status is PhysicsStatus.Removed or PhysicsStatus.Refused)
                continue;

            Put(body, bodyRecord, _frames[0], record.ToWorld(InterpolatedPoseInFrameOf(body)));
        }

        record.IsRemoved = true;
    }

    /// <summary>The frame of reference <paramref name="body"/> is in, or was put in last.</summary>
    public ReferenceFrame FrameOf(BodyId body) => new(FindAny(body).FrameAsked.Index);

    /// <summary>Puts <paramref name="body"/> in <paramref name="frame"/> with its origin at <paramref name="pose"/>
    /// there, as <see cref="SetPose(BodyId, in Pose)"/> does. From another frame it goes on as fast against the new one
    /// as it went against that, letting go of what it touched; a joint holds nothing until both its bodies are in one
    /// frame.</summary>
    public void SetPose(BodyId body, ReferenceFrame frame, in Pose pose)
    {
        RequireFinite(pose.Position, nameof(pose));
        RequireTurn(pose.Rotation, nameof(pose));
        Put(body, FindToActOn(body), FindFrame(frame), pose);
    }

    /// <summary>Where to draw <paramref name="body"/> now in its <see cref="FrameOf"/>, as
    /// <see cref="InterpolatedPoseOf"/> tells it in the world: the same while it rests there, wherever the frame goes.
    /// </summary>
    public Pose InterpolatedPoseInFrameOf(BodyId body)
    {
        var record = FindAny(body);
        if (record.JumpBatch != 0)
            return record.JumpPose;

        var blend = MeasureBlend();
        var turn = QuaternionF.Slerp(record.PreviousPose.Rotation, record.Pose.Rotation, blend);
        // Its center of mass in its own axes: the point it turns about, carried from each pose to blend between.
        var center = Vector3F.Transform(record.CenterOfMass.OffsetFrom(record.Pose.Position),
            QuaternionF.Conjugate(record.Pose.Rotation));
        var from = record.PreviousPose.TransformPoint(center);
        var to = record.Pose.TransformPoint(center);
        return new Pose(WorldPosition.Lerp(from, to, blend) - Vector3F.Transform(center, turn), turn);
    }

    // Drawn where it was put, not back where the steps under way leave it, until the step of the jump is read.
    private void Put(BodyId body, SimulatedBody record, SimulatedFrame frame, in Pose pose)
    {
        var turn = frame.TurnFrom(record.FrameAsked);
        record.FrameAsked = frame;
        record.JumpPose = new Pose(pose.Position, QuaternionF.Normalize(pose.Rotation));
        if (record.JumpBatch == 0)
            _jumpingBodies.Add(body);

        record.JumpBatch = _handedBatches + 1;
        _commands.Add(new SimulationCommand
        {
            Kind = SimulationCommandKind.SetPose, Slot = body.Index, Pose = pose, Frame = frame.Index, Turn = turn
        });
    }

    private void AskGravity(SimulatedFrame frame, in GravityField gravity) =>
        _commands.Add(new SimulationCommand
        {
            Kind = SimulationCommandKind.SetGravity, Frame = frame.Index, Gravity = gravity
        });

    private SimulatedFrame FindFrame(ReferenceFrame frame)
    {
        ThrowIfDisposed();
        if (frame.Index >= _frames.Count || _frames[frame.Index].IsRemoved)
            throw new ArgumentException($"{frame} is not in the simulation.", nameof(frame));

        return _frames[frame.Index];
    }

    private SimulatedFrame FindOwnFrame(ReferenceFrame frame) =>
        frame == ReferenceFrame.World
            ? throw new ArgumentException("The world is no frame to move or take out.", nameof(frame))
            : FindFrame(frame);

    private static void RequireFrameTurn(Quaternion<double> rotation)
    {
        var lengthSquared = rotation.LengthSquared();
        if (!(lengthSquared > 1e-12) || !double.IsFinite(lengthSquared))
            throw new ArgumentException("A rotation must be a finite quaternion, not zero.", nameof(rotation));
    }
}
