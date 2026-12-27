using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Contracts;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Classification.Requests;

/// <summary>Listens for tag requests from other programs while the app runs, on a socket only the user can open. When it cannot listen, the app runs on without it.</summary>
/// <param name="handler">Answers the requests.</param>
/// <param name="logger">Receives failures, never paths or tags.</param>
/// <param name="socketPath">The socket file; see <see cref="PhotoManagerSocket"/>.</param>
/// <param name="ready">Listening waits for this.</param>
internal sealed class TagRequestServer(TagRequestHandler handler, ILogger<TagRequestServer> logger, string socketPath, ClassificationReady ready) : BackgroundService
{
    /// <summary>The socket file.</summary>
    public string SocketPath => socketPath;

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await using var server = UnixSocketIpc.CreateServer(socketPath, error => ClassificationLog.TagRequestConnectionFailed(logger, error.Value?.GetType().Name), logger);
        server.MapCommand<TagFiles>(handler.HandleAsync);
        server.MapCommand<UntagFiles>(handler.HandleAsync);
        server.MapQuery<GetTaggingResult, TaggingResult>(handler.HandleAsync);
        try
        {
            await ready.WaitAsync(stoppingToken);
            if (await server.StartAsync(stoppingToken) is Fail<Unit, IpcError> { Error: var error })
            {
                ClassificationLog.TagRequestsNotServed(logger, error is ListenFailed failed ? failed.Reason : error.Value?.GetType().Name);

                return;
            }

            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }
}
