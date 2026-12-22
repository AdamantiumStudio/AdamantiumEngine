using System;
using System.Reflection;
using Adamantium.Graphics.Core;

namespace Adamantium.Engine.GraphicsTests;

/// <summary>A render device of no card, whose members answer as a test says.</summary>
public class StandInDevice : DispatchProxy
{
    private Func<string, object> _answer;

    /// <summary>One that answers a member's name with what <paramref name="answer"/> gives, null being the default.
    /// </summary>
    public static IGraphicsDevice Make(Func<string, object> answer)
    {
        var made = Create<IGraphicsDevice, StandInDevice>();
        ((StandInDevice)made)._answer = answer;
        return made;
    }

    protected override object Invoke(MethodInfo method, object[] arguments)
    {
        var type = method!.ReturnType;
        return _answer(method.Name) ??
               (type.IsValueType && type != typeof(void) ? Activator.CreateInstance(type) : null);
    }
}
