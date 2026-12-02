using Adamantium.Core;
using Adamantium.ECS;
using Adamantium.Multiverse;
using Adamantium.Multiverse.Input;

namespace Adamantium.UniverseHost.TestGame;

/// <summary>Looking around as a game does: while the left button is held over the frames, the pointer is held and the
/// cursor is a crosshair; let go, both come back.</summary>
public sealed class LookService : GameService
{
    public LookService(EntityWorld world) : base(world)
    {
    }

    public override void Update(AppTime appTime)
    {
        if (!EntityWorld.Satellites.TryGet<IInputRouting>(out var routing) || routing.PointerInput is not { } input)
        {
            return;
        }

        if (input.IsMouseButtonPressed(MouseButton.Left))
        {
            input.Cursor = OutputCursor.CrossHair;
            input.HoldPointer(true);
        }
        else if (input.IsMouseButtonReleased(MouseButton.Left))
        {
            input.HoldPointer(false);
            input.Cursor = OutputCursor.Arrow;
        }
    }
}
