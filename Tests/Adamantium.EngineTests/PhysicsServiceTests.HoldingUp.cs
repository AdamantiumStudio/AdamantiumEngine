using Adamantium.DarkMatter;

namespace Adamantium.EngineTests;

public partial class PhysicsServiceTests
{
    private sealed class HoldingUp(BodyId body) : IStepHook
    {
        public int Steps;

        public void OnStep(StepActions step)
        {
            Steps++;
            step.ApplyForce(body, -step.GravityOf(body) * step.MassOf(body));
        }
    }
}
