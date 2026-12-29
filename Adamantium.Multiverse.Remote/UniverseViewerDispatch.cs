using Adamantium.Mathematics;
using MessagePack;

namespace Adamantium.Multiverse.Remote;

/// <summary>The viewer's end of the link: what its host tells, given to the viewer on the link's reading thread, in
/// order.</summary>
internal sealed class UniverseViewerDispatch(IUniverseViewer viewer) : IRemoteHandler
{
    public void Hear(int method, ref MessagePackReader arguments)
    {
        switch ((ViewerMethod)method)
        {
            case ViewerMethod.Greet:
                viewer.Greet(MessagePackSerializer.Deserialize<RemoteHello>(ref arguments, RemoteLink.Options));
                break;
            case ViewerMethod.ShowSurface:
                viewer.ShowSurface(MessagePackSerializer.Deserialize<RemoteSurface>(ref arguments, RemoteLink.Options));
                break;
            case ViewerMethod.ShowFrame:
                viewer.ShowFrame(arguments.ReadUInt64());
                break;
            case ViewerMethod.EndUniverse:
                viewer.EndUniverse();
                break;
            case ViewerMethod.ShowCursor:
                viewer.ShowCursor((OutputCursor)arguments.ReadInt32());
                break;
            case ViewerMethod.HoldPointer:
                var hold = arguments.ReadBoolean();
                var x = arguments.ReadSingle();
                viewer.HoldPointer(hold, new Vector2F(x, arguments.ReadSingle()));
                break;
            case ViewerMethod.ShowInputMethodCaret:
                var left = arguments.ReadSingle();
                var top = arguments.ReadSingle();
                var width = arguments.ReadSingle();
                viewer.ShowInputMethodCaret(new Rectangle<float>(left, top, width, arguments.ReadSingle()));
                break;
            case ViewerMethod.EnableInputMethod:
                viewer.EnableInputMethod(arguments.ReadBoolean());
                break;
            default:
                throw new InvalidOperationException($"{(ViewerMethod)method} is not a notice of the viewer.");
        }
    }

    public void Answer(int method, int id, ref MessagePackReader arguments) =>
        throw new InvalidOperationException("The viewer answers no calls.");

    public void CallOff(int id)
    {
    }
}
