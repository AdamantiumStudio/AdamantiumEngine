using Adamantium.Vulkan.Core;

namespace Adamantium.Graphics.Core;

/// <summary>A timeline semaphore as a resource of its device - signaled by the frame that makes something, waited on by
/// the frames on other queues that read it: it goes with the device if the device goes first.</summary>
public sealed class TimelineSemaphore : GraphicsResource
{
    public TimelineSemaphore(IGraphicsDevice home, string name) : base(home, name)
    {
        Semaphore = home.CreateTimelineSemaphore();
    }

    public Semaphore Semaphore { get; }

    public ulong Value => GraphicsDevice.TimelineValueOf(Semaphore);

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            GraphicsDevice.Destroy(Semaphore);
        }

        base.Dispose(disposeManagedResources);
    }
}
