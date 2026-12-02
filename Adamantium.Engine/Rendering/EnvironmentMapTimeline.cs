using Adamantium.Graphics.Core;
using Adamantium.Vulkan.Core;

namespace Adamantium.Engine.Rendering;

/// <summary>The timeline an <see cref="EnvironmentMap"/> signals once its cubes are made, as a resource of its device:
/// it goes with the device if the device goes first.</summary>
internal sealed class EnvironmentMapTimeline : GraphicsResource
{
    public EnvironmentMapTimeline(IGraphicsDevice home) : base(home, "Environment map timeline")
    {
        Semaphore = home.CreateTimelineSemaphore();
    }

    public Semaphore Semaphore { get; }

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            GraphicsDevice.Destroy(Semaphore);
        }

        base.Dispose(disposeManagedResources);
    }
}
