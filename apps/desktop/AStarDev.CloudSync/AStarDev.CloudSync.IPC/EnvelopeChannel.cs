using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.IPC;

/// <summary>Sends and receives envelopes over one connection. Safe for concurrent senders.</summary>
internal sealed class EnvelopeChannel(Stream stream) : IAsyncDisposable
{
    private readonly SemaphoreSlim sendLock = new(1, 1);

    /// <summary>Encodes the envelope and writes it as one frame. Concurrent senders take turns, so frames never interleave on the stream.</summary>
    public async Task<Result<Unit, IpcError>> SendAsync(Envelope envelope, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await IpcJson.Encode(envelope).BindAsync(encoded => WriteExclusivelyAsync(encoded, cancellationToken));
    }

    /// <summary>A peer that closed the connection is reported as <see cref="ConnectionLost"/>.</summary>
    public async Task<Result<Envelope, IpcError>> ReceiveAsync(CancellationToken cancellationToken)
        => (await FrameCodec.ReadAsync(stream, cancellationToken)).Bind(read => read is Frame frame
            ? IpcJson.Decode(frame.Payload)
            : new Fail<Envelope, IpcError>(new ConnectionLost("The peer closed the connection.")));

    /// <summary>Closes the connection's stream. The channel owns the stream, so callers never dispose it themselves.</summary>
    public ValueTask DisposeAsync() => stream.DisposeAsync();

    private async Task<Result<Unit, IpcError>> WriteExclusivelyAsync(byte[] bytes, CancellationToken cancellationToken)
    {
        await sendLock.WaitAsync(cancellationToken);
        try
        {
            return await FrameCodec.WriteAsync(stream, bytes, cancellationToken);
        }
        finally
        {
            sendLock.Release();
        }
    }
}
