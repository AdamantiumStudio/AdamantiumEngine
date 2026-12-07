namespace Adamantium.Pulsar.Tests;

/// <summary>A bus processor that throws the first time it is called, and changes nothing after.</summary>
internal sealed class ThrowingOnce : IBusProcessor
{
    private bool _threw;

    public void Process(AudioBlock block)
    {
        if (!_threw)
        {
            _threw = true;
            throw new InvalidOperationException("once");
        }
    }
}
