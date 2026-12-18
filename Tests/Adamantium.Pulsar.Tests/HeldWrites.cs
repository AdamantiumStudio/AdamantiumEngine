namespace Adamantium.Pulsar.Tests;

/// <summary>A file whose writes after the first wait until they are let through.</summary>
internal sealed class HeldWrites : MemoryStream
{
    private readonly ManualResetEventSlim _let = new();
    private bool _written;

    public void Let() => _let.Set();

    public override void Write(byte[] buffer, int offset, int count)
    {
        if (_written)
        {
            _let.Wait();
        }

        _written = true;
        base.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer) => Write(buffer.ToArray(), 0, buffer.Length);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _let.Dispose();
        }

        base.Dispose(disposing);
    }
}
