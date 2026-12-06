namespace Adamantium.Engine.EntityServices;

// A camera's lens as the rendering has seen it: the wettings already seen, when the last of them began, in the
// processor's seconds, and the seed its water is laid out by.
internal sealed class LensWetting
{
    public int Seen { get; set; }

    public double WetAt { get; set; } = double.NegativeInfinity;

    public int Seed { get; set; }
}
