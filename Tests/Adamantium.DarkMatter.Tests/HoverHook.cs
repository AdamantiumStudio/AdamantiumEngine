namespace Adamantium.DarkMatter.Tests;

/// <summary>A push holding a body up against gravity, step by step.</summary>
internal sealed class HoverHook : IStepHook
{
    private readonly BodyId _body;

    public HoverHook(BodyId body) => _body = body;

    public int Steps { get; private set; }

    public void OnStep(StepActions step)
    {
        Steps++;
        step.ApplyForce(_body, -step.GravityOf(_body) * step.MassOf(_body));
    }
}
