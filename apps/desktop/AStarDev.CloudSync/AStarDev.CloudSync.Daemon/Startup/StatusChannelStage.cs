using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon.Startup;

/// <summary>Runs right after process start, once this daemon holds the instance lock: starts the IPC server answering only <see cref="GetDaemonStatus"/>, so the UI can show each later startup step.</summary>
internal sealed class StatusChannelStage(IIpcServer server, StartupProgress progress, ILogger<StatusChannelStage> logger) : IStartupStage
{
    /// <inheritdoc/>
    public string Name => ApplicationConstants.StatusChannelStageName;

    /// <inheritdoc/>
    /// <remarks>Every other request fails with <see cref="HandlerFailed"/> until <see cref="IpcHostedService"/> maps its handler. A server that cannot listen is a <see cref="StartupError"/>.</remarks>
    public async Task<Result<Unit, StartupError>> ExecuteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        server.MapQuery((GetDaemonStatus _, CancellationToken _) => AnswerStatus());

        return await server.StartAsync(cancellationToken) switch
        {
            Ok<Unit> ok => ok,
            Fail<IpcError> fail => new Fail<StartupError>(IpcStartupErrors.From(fail.Error))
        };
    }

    private Task<Result<DaemonStatusView, IpcError>> AnswerStatus()
    {
        var status = progress.Current;
        DaemonLog.AnsweringDaemonStatus(logger, nameof(GetDaemonStatus), status.State);

        return Task.FromResult<Result<DaemonStatusView, IpcError>>(new Ok<DaemonStatusView>(status));
    }
}
