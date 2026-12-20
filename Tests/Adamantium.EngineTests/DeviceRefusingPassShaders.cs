using System;
using System.Reflection;

namespace Adamantium.EngineTests;

/// <summary>A device that cannot make the shaders of any effect pass, and does nothing else.</summary>
public class DeviceRefusingPassShaders : DispatchProxy
{
    protected override object Invoke(MethodInfo targetMethod, object[] args) =>
        targetMethod?.Name == "CreateEffectPassShaders"
            ? throw new NotSupportedException("This device makes no pass shaders.")
            : throw new NotImplementedException(targetMethod?.Name);
}
