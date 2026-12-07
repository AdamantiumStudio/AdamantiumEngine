using Adamantium.ECS.Components;
using Adamantium.Graphics.Core;

namespace Adamantium.Engine.EntityServices;

/// <summary>Something drawn over a frame a <see cref="ForwardPlusRenderingProcessor"/> has drawn, as the screen shows it -
/// after the tone mapping - reading a copy of the frame as it was: what is on the camera's lens, say. An entity service
/// of the world is one, drawn by the <see cref="FrameOverlayProcessor"/> that comes with the scene's processor; the frame
/// is copied only while one of them draws over it, and frames drawn for environment captures are left as they are.</summary>
public interface IOverFrameDrawing
{
    /// <summary>Whether it draws over the frame seen through <paramref name="camera"/> now.</summary>
    bool DrawsOver(Camera camera);

    /// <summary>Draws over the target bound on <paramref name="device"/>, seen through <paramref name="camera"/>;
    /// <paramref name="frame"/> is a copy of the frame before any drawing over it, one sample a pixel, for its shaders to
    /// read - drawn over the whole target, <see cref="OverTargetDrawing.DrawOverTarget"/>, say. The device's state is its
    /// own to set.</summary>
    void DrawOverFrame(IGraphicsDevice device, Camera camera, ITexture frame);

    /// <summary>Lets go of what it holds on <paramref name="device"/>: the drawing on it is over - its window closed, or
    /// its output moved to another device. What frames in flight may still read is let go once they are done
    /// (<see cref="IGraphicsDevice.AddToDeferDisposeQueue"/>); drawn on it again, it makes it anew.</summary>
    void ReleaseDevice(IGraphicsDevice device);
}
