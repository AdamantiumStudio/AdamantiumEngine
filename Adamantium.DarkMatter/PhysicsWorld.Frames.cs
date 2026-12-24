using System.Collections.Generic;
using Adamantium.DarkMatter.Dynamics;

namespace Adamantium.DarkMatter;

// Frames of reference: bodies of one stand by its own origin and meet only each other, so the bodies of all of them are
// in one tree and are solved together.
internal sealed partial class PhysicsWorld
{
    private readonly List<GravityField> _gravityOfFrame;

    /// <inheritdoc/>
    public Vector3F Gravity
    {
        get => _gravityOfFrame[0].PullAt(WorldPosition.Zero);
        set
        {
            RequireFinite(value, nameof(value));
            SetGravity(0, GravityField.Uniform(value));
        }
    }

    /// <inheritdoc/>
    public void SetGravity(int frame, in GravityField gravity)
    {
        while (_gravityOfFrame.Count <= frame)
        {
            _gravityOfFrame.Add(default);
        }

        if (_gravityOfFrame[frame] == gravity)
            return;

        _gravityOfFrame[frame] = gravity;
        for (var index = 0; index < _slotCount; index++)
        {
            ref var body = ref _bodies[index];
            if (body.IsUsed && body.Frame == frame && body.IsDynamic && body.GravityScale != 0)
                WakeIsland(index);
        }
    }

    /// <inheritdoc/>
    public Vector3F GetGravity(BodyHandle body) => MeasureGravity(_bodies[Resolve(body)]);

    /// <inheritdoc/>
    public int GetFrame(BodyHandle body) => _bodies[Resolve(body)].Frame;

    /// <inheritdoc/>
    public void SetPose(BodyHandle body, in Pose pose, int frame, QuaternionF turn)
    {
        var index = Resolve(body);
        if (_bodies[index].Frame != frame)
        {
            RequireFinite(pose.Position, nameof(pose));
            NormalizeRotation(pose.Rotation, nameof(pose));
            TakeFrame(index, frame, turn);
        }

        SetPose(body, pose);
    }

    // What it touched stays behind; it goes on as fast, its velocities turned into the new frame's axes.
    private void TakeFrame(int index, int frame, QuaternionF turn)
    {
        TearOffContacts(index);
        ref var state = ref _bodies[index];
        state.Frame = frame;
        state.LinearVelocity = Vector3F.Transform(state.LinearVelocity, turn);
        state.AngularVelocity = Vector3F.Transform(state.AngularVelocity, turn);
        state.Force = Vector3F.Transform(state.Force, turn);
        state.Torque = Vector3F.Transform(state.Torque, turn);
        for (var part = state.FirstPart; part != NoPart; part = _parts[part].Next)
        {
            _parts[part].Frame = frame;
        }

        Mark(index, BodyMarks.Moved | BodyMarks.Placed);
    }

    private Vector3F MeasureGravity(in BodyState body) => _gravityOfFrame[body.Frame].PullAt(body.Position);
}
