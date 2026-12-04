using System.Threading.Channels;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Asks the <see cref="QueuePublisher"/> to look now, without making the caller wait for it. Requests made before the publisher has answered the last one count as one.</summary>
internal sealed class PublishRequests
{
    private readonly Channel<bool> pending = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>Asks for one look. Never blocks and never fails.</summary>
    public void Request() => pending.Writer.TryWrite(true);

    /// <summary>Yields once for every look asked for, waiting while none is.</summary>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>.</param>
    public IAsyncEnumerable<bool> ReadAllAsync(CancellationToken cancellationToken) => pending.Reader.ReadAllAsync(cancellationToken);
}
