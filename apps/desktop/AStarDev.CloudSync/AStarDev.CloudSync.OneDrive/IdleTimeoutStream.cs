using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>A download body that fails an asynchronous read with an <see cref="IOException"/> when no bytes arrive within the idle timeout, so a stalled connection cannot hang its reader.</summary>
/// <param name="inner">The response body, disposed with this stream.</param>
/// <param name="idleTimeout">How long one asynchronous read may wait for bytes. Synchronous reads are not limited.</param>
internal sealed class IdleTimeoutStream(Stream inner, TimeSpan idleTimeout) : Stream
{
    /// <inheritdoc/>
    public override bool CanRead => inner.CanRead;

    /// <inheritdoc/>
    public override bool CanSeek => inner.CanSeek;

    /// <inheritdoc/>
    public override bool CanWrite => inner.CanWrite;

    /// <inheritdoc/>
    public override long Length => inner.Length;

    /// <inheritdoc/>
    public override long Position
    {
        get => inner.Position;
        set => inner.Position = value;
    }

    /// <inheritdoc/>
    /// <remarks>Throws <see cref="IOException"/> when no bytes arrive within the idle timeout. Cancelling <paramref name="cancellationToken"/> still propagates as <see cref="OperationCanceledException"/>.</remarks>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        idle.CancelAfter(idleTimeout);

        return await TimeoutGuard.UnlessTimedOutAsync(inner.ReadAsync(buffer, idle.Token).AsTask(), cancellationToken).ConfigureAwait(false) switch
        {
            Some<int> read => read.Value,
            None<int> => throw Stalled()
        };
    }

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

    /// <inheritdoc/>
    public override void Flush() => inner.Flush();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

    /// <inheritdoc/>
    public override void SetLength(long value) => inner.SetLength(value);

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();

        base.Dispose(disposing);
    }

    private IOException Stalled() => new($"No bytes arrived for {idleTimeout.TotalSeconds} seconds.");
}
