namespace Adamantium.Pulsar.Tests;

/// <summary>The part of a stream from where it stands to its end, as a stream of its own: its first byte at 0.</summary>
internal sealed class ContainedStream(Stream outer) : Stream
{
    private readonly long _start = outer.Position;

    public override bool CanRead => true;

    public override bool CanSeek => true;

    public override bool CanWrite => false;

    public override long Length => outer.Length - _start;

    public override long Position
    {
        get => outer.Position - _start;
        set => outer.Position = value + _start;
    }

    public override int Read(byte[] buffer, int offset, int count) => outer.Read(buffer, offset, count);

    public override long Seek(long offset, SeekOrigin origin) => origin switch
    {
        SeekOrigin.Begin => outer.Seek(offset + _start, SeekOrigin.Begin) - _start,
        _ => outer.Seek(offset, origin) - _start,
    };

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            outer.Dispose();
        }

        base.Dispose(disposing);
    }
}
