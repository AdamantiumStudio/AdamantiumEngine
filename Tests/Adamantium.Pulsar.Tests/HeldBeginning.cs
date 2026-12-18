namespace Adamantium.Pulsar.Tests;

/// <summary>A file whose first write waits until let: the beginning of a file held, so what comes meanwhile can be seen.
/// </summary>
internal sealed class HeldBeginning : MemoryStream
{
    private readonly ManualResetEventSlim _let = new();
    private readonly ManualResetEventSlim _begun = new();

    public void Let() => _let.Set();

    public bool WaitBegun(TimeSpan timeout) => _begun.Wait(timeout);

    public override void Write(byte[] buffer, int offset, int count)
    {
        _begun.Set();
        _let.Wait();
        base.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer) => Write(buffer.ToArray(), 0, buffer.Length);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _let.Set();
        }

        base.Dispose(disposing);
    }
}
