using System.Net;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>One upload session chunk, sent in slices so each slice that leaves for the network can restart a stall timer.</summary>
/// <param name="bytes">The chunk's bytes, which must stay unchanged until the request completes.</param>
/// <param name="progressed">Called after each slice is written; it must be cheap and must not throw.</param>
internal sealed class ChunkContent(ReadOnlyMemory<byte> bytes, Action progressed) : HttpContent
{
    private const int SliceSize = 64 * 1024;

    /// <inheritdoc/>
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => SerializeToStreamAsync(stream, context, CancellationToken.None);

    /// <inheritdoc/>
    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
    {
        for (var offset = 0; offset < bytes.Length; offset += SliceSize)
        {
            await stream.WriteAsync(bytes.Slice(offset, Math.Min(SliceSize, bytes.Length - offset)), cancellationToken).ConfigureAwait(false);
            progressed();
        }
    }

    /// <inheritdoc/>
    protected override bool TryComputeLength(out long length)
    {
        length = bytes.Length;

        return true;
    }
}
