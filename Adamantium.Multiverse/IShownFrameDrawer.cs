using Adamantium.Graphics.Core;

namespace Adamantium.Multiverse;

/// <summary>Draws over an output's frame at the size it is shown at (<see cref="UniverseOutput.ShownSize"/>), so what
/// it draws stays sharp over a scene drawn smaller.</summary>
public interface IShownFrameDrawer
{
    /// <summary>The frame just drawn, stretched to the size it is shown at, with what is drawn over it; null with
    /// nothing to draw apart, the frame then shown as it is. Called once a frame, after its rendering has ended and
    /// before it is submitted; the picture is left drawn into, as the frame is.</summary>
    ITexture DrawShownFrame();
}
