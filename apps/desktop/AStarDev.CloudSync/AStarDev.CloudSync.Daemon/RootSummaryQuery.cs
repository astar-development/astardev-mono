using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetRemoteRootSummary"/> by listing the drive root through <see cref="ICloudProvider"/>.</summary>
internal sealed class RootSummaryQuery(ICloudProvider provider, IAccountStore accounts)
{
    /// <summary>Lists the root and counts what is directly under it.</summary>
    /// <returns>The count, or <see cref="HandlerFailed"/> carrying the provider's failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<RemoteRootSummaryView, IpcError>> HandleAsync(GetRemoteRootSummary query, CancellationToken cancellationToken)
        => await AccountIdentifiers.FindAsync(accounts, query.AccountId, cancellationToken) switch
        {
            Ok<string, IpcError> account => await SummariseAsync(account.Value, cancellationToken),
            Fail<string, IpcError> fail => new Fail<RemoteRootSummaryView, IpcError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<RemoteRootSummaryView, IpcError>> SummariseAsync(string account, CancellationToken cancellationToken)
        => await provider.GetSnapshotAsync(account, new RemoteItemId(ApplicationConstants.DriveRootItemId), null, cancellationToken) switch
        {
            Ok<ProviderSnapshotPage, ProviderError> page => new Ok<RemoteRootSummaryView, IpcError>(new RemoteRootSummaryView(page.Value.Items.Count)),
            Fail<ProviderSnapshotPage, ProviderError> fail => new Fail<RemoteRootSummaryView, IpcError>(new HandlerFailed(ProviderErrorMessages.Describe(fail.Error))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
}
