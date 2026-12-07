namespace Adamantium.Pulsar.Tests;

/// <summary>A bus processor that throws each time it is called.</summary>
internal sealed class Throwing : IBusProcessor
{
    public const string Message = "out of the processor";

    public int Calls { get; private set; }

    public void Process(AudioBlock block)
    {
        Calls++;
        throw new InvalidOperationException(Message);
    }
}
