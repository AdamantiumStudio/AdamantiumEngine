using System;

namespace Adamantium.DarkMatter.Tests;

/// <summary>A hook that fails at its first step.</summary>
internal sealed class FailingHook : IStepHook
{
    public void OnStep(StepActions step) => throw new NotSupportedException("It fails.");
}
