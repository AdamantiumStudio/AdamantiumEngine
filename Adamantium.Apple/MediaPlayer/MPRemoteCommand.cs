using System;
using Adamantium.Apple.Foundation;
using Adamantium.Apple.ObjectiveC;

namespace Adamantium.Apple.MediaPlayer;

/// <summary>A command of <see cref="MPRemoteCommandCenter"/>: who answers it, whether it can be given.</summary>
public static unsafe class MPRemoteCommand
{
    /// <summary>MPRemoteCommandHandlerStatusSuccess: what an answering method returns, an NSInteger.</summary>
    public const nint Success = 0;

    private static readonly IntPtr AddTargetSelector = ObjCRuntime.RegisterSelector("addTarget:action:");
    private static readonly IntPtr RemoveTargetSelector = ObjCRuntime.RegisterSelector("removeTarget:");
    private static readonly IntPtr SetEnabledSelector = ObjCRuntime.RegisterSelector("setEnabled:");
    private static readonly IntPtr PositionSelector = ObjCRuntime.RegisterSelector("positionTime");

    /// <summary>Sends <paramref name="selector"/> to <paramref name="target"/>, which is not retained, each time the
    /// command is given; it takes the event and returns whether it was done (<see cref="Success"/>).</summary>
    public static void AddTarget(IntPtr command, IntPtr target, string selector) =>
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr, void>)ObjCRuntime.MessageSend)(command, AddTargetSelector,
            target, ObjCRuntime.RegisterSelector(selector));

    public static void RemoveTarget(IntPtr command, IntPtr target) =>
        NSObject.Send(command, RemoveTargetSelector, target);

    /// <summary>Whether the system lets the user give the command.</summary>
    public static void SetEnabled(IntPtr command, bool isEnabled) =>
        NSObject.Send(command, SetEnabledSelector, isEnabled);

    /// <summary>Of an event of <see cref="MPRemoteCommandCenter.ChangePosition"/>, where to, in seconds.</summary>
    public static double PositionOf(IntPtr commandEvent) => NSObject.SendForDouble(commandEvent, PositionSelector);
}
