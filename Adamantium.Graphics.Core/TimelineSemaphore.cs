namespace Adamantium.Graphics.Core;

/// <summary>A timeline semaphore as a resource of its device - signaled by the frame that makes something, waited on by
/// the frames on other queues that read it: it goes with the device if the device goes first.</summary>
public sealed class TimelineSemaphore : GraphicsResource
{
    public TimelineSemaphore(IGraphicsDevice home, string name) : base(home, name)
    {
        Implementation = home.CreateTimelineImplementation();
    }

    public ITimelineImplementation Implementation { get; }

    public ulong Value => Implementation.Value;

    protected override void Dispose(bool disposeManagedResources)
    {
        if (disposeManagedResources)
        {
            Implementation?.Dispose();
        }

        base.Dispose(disposeManagedResources);
    }
}
