namespace Adamantium.Pulsar.Tests;

/// <summary>A thread's context as a UI loop is: what is posted to it waits for the test to run it, on its own thread.
/// </summary>
internal sealed class QueuedContext : SynchronizationContext
{
    private readonly Queue<KeyValuePair<SendOrPostCallback, object>> _posted = new();

    public override void Post(SendOrPostCallback d, object state)
    {
        lock (_posted)
        {
            _posted.Enqueue(new KeyValuePair<SendOrPostCallback, object>(d, state));
        }
    }

    /// <summary>Runs what was posted, and what that posts, until nothing is left.</summary>
    public void Run()
    {
        while (true)
        {
            KeyValuePair<SendOrPostCallback, object> next;
            lock (_posted)
            {
                if (!_posted.TryDequeue(out next))
                    return;
            }

            next.Key(next.Value);
        }
    }
}
