namespace Adamantium.Pulsar.Tests;

/// <summary>A file whose disk fills up after its first write.</summary>
internal sealed class FailingWrites : MemoryStream
{
    private bool _written;

    public override void Write(byte[] buffer, int offset, int count)
    {
        if (_written)
        {
            throw new IOException("The disk is full.");
        }

        _written = true;
        base.Write(buffer, offset, count);
    }

    public override void Write(ReadOnlySpan<byte> buffer) => Write(buffer.ToArray(), 0, buffer.Length);
}
