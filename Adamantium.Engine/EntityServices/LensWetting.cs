namespace Adamantium.Engine.EntityServices;

// A camera's lens as the rendering has seen it: the wettings already seen, and when the last of them began, in the
// processor's seconds.
internal sealed class LensWetting
{
    public int Seen { get; set; }

    public double WetAt { get; set; } = double.NegativeInfinity;
}
