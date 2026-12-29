namespace Adamantium.Pulsar.Live;

/// <summary>A network stream whose read gives up when nothing comes for so long, or when it is canceled: a station that
/// fell silent is a drop, not a read that waits for ever.</summary>
internal sealed class TimedReadStream(Stream stream, TimeSpan timeout) : Stream
{
    private CancellationTokenSource _wait = new();

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <exception cref="IOException">Nothing came for the time it waits.</exception>
    /// <exception cref="OperationCanceledException">It was canceled.</exception>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        // One that gave up is not reset: a new one waits.
        if (!_wait.TryReset())
        {
            _wait.Dispose();
            _wait = new CancellationTokenSource();
        }

        _wait.CancelAfter(timeout);
        try
        {
            await using (cancellationToken
                .UnsafeRegister(static wait => ((CancellationTokenSource)wait).Cancel(), _wait))
            {
                return await stream.ReadAsync(buffer, _wait.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IOException($"Nothing came for {timeout.TotalSeconds:0} s.");
        }
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _wait.Dispose();
            stream.Dispose();
        }

        base.Dispose(disposing);
    }
}
