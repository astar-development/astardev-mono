using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon.Startup;

/// <summary>The daemon status while it starts: the startup stages report each step here, and every change is pushed to subscribed UIs as <see cref="DaemonStatusChanged"/>.</summary>
internal sealed class StartupProgress(IIpcServer server, TimeProvider timeProvider, ILogger<StartupProgress> logger)
{
    /// <summary>The status <see cref="GetDaemonStatus"/> answers with: <see cref="DaemonState.Starting"/> on <see cref="StartupStep.StartingServices"/> until a stage reports, <see cref="DaemonState.Running"/> after <see cref="ReadyAsync"/>.</summary>
    public DaemonStatusView Current { get; private set; } = new(DaemonState.Starting, ApplicationConstants.DaemonVersion, timeProvider.GetUtcNow(), StartupStep.StartingServices);

    /// <summary>Moves startup on to <paramref name="step"/>. A failed publish is logged and dropped: a UI that missed it reads <see cref="Current"/> on its next status query.</summary>
    public Task ReportAsync(StartupStep step, CancellationToken cancellationToken) => ChangeAsync(Current with { Step = step, Detail = null }, cancellationToken);

    /// <summary>Moves startup on to <paramref name="step"/> for the account or sync job named <paramref name="detail"/>. A failed publish is logged and dropped.</summary>
    public Task ReportAsync(StartupStep step, string detail, CancellationToken cancellationToken) => ChangeAsync(Current with { Step = step, Detail = detail }, cancellationToken);

    /// <summary>Marks startup finished: the status becomes <see cref="DaemonState.Running"/> on <see cref="StartupStep.Ready"/>. Call once every request handler is mapped. A failed publish is logged and dropped.</summary>
    public Task ReadyAsync(CancellationToken cancellationToken) => ChangeAsync(Current with { State = DaemonState.Running, Step = StartupStep.Ready, Detail = null }, cancellationToken);

    private async Task ChangeAsync(DaemonStatusView status, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Current = status;
        if (await server.PublishAsync(new DaemonStatusChanged(status), cancellationToken) is Fail<Unit, IpcError> fail) DaemonLog.PublishFailed(logger, nameof(DaemonStatusChanged), fail.Error.Value, ErrorInfo.CodeOf(fail.Error.Value));
    }
}
