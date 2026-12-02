using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon.Startup;

/// <summary>Stage 6 marker: <see cref="IpcHostedService"/> maps every request handler right after the startup sequence, so UI requests other than the status are only answered after recovery.</summary>
internal sealed class AcceptConnectionsStage : IStartupStage
{
    /// <inheritdoc/>
    public string Name => ApplicationConstants.AcceptConnectionsStageName;

    /// <inheritdoc/>
    public Task<Result<Unit, StartupError>> ExecuteAsync(CancellationToken cancellationToken)
        => Task.FromResult<Result<Unit, StartupError>>(new Ok<Unit, StartupError>(Unit.Instance));
}
