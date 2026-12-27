using Adamantium.DarkMatter;

namespace Adamantium.EngineTests;

/// <summary>Remembers the last step's number and the frame of reference it told its body in.</summary>
internal sealed class FrameHook(BodyId body) : IStepHook
{
    public ReferenceFrame? Frame { get; private set; }

    public long Step { get; private set; }

    public void OnStep(StepActions step)
    {
        Frame = step.FrameOf(body);
        Step = step.StepNumber;
    }
}
