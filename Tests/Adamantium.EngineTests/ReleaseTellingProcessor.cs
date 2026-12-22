using Adamantium.Engine.EntityServices;

namespace Adamantium.EngineTests;

/// <summary>A rendering processor that counts how many times it made and let go of what it draws with.</summary>
internal sealed class ReleaseTellingProcessor : RenderingProcessor
{
    public int Created { get; private set; }

    public int Released { get; private set; }

    protected override void CreateDeviceResources()
    {
        Created++;
        base.CreateDeviceResources();
    }

    protected internal override void ReleaseDeviceResources()
    {
        Released++;
        base.ReleaseDeviceResources();
    }
}
