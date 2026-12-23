namespace Adamantium.DarkMatter.Tests;

/// <summary>A hook that puts a body at a pose in its first step.</summary>
internal sealed class PutHook : IStepHook
{
    private readonly BodyId _body;
    private readonly Pose _pose;
    private bool _put;

    public PutHook(BodyId body, Pose pose)
    {
        _body = body;
        _pose = pose;
    }

    public void OnStep(StepActions step)
    {
        if (_put)
            return;

        _put = true;
        step.SetPose(_body, _pose);
    }
}
