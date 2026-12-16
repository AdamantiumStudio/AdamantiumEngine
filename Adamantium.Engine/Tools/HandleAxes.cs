namespace Adamantium.Engine.Tools;

/// <summary>Along which axes the move and rotation handles stand: the world's, the target's own, or the view's.</summary>
public enum HandleAxes
{
    /// <summary>The world's axes, the same for every target.</summary>
    World,

    /// <summary>The target's own axes, as it is turned in the world.</summary>
    Own,

    /// <summary>The view's axes: across the screen, up it, and into it - what faces the camera is moved in its plane.</summary>
    View
}
