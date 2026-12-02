using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetDriveInfo"/> by asking <see cref="ICloudProvider"/> for the drive facts.</summary>
internal sealed class DriveInfoQuery(ICloudProvider provider, IAccountStore accounts)
{
    /// <summary>Reads the storage figures from the provider.</summary>
    /// <returns>The figures, or <see cref="HandlerFailed"/> carrying the provider's failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<DriveInfoView, IpcError>> HandleAsync(GetDriveInfo query, CancellationToken cancellationToken)
        => await AccountIdentifiers.FindAsync(accounts, query.AccountId, cancellationToken) switch
        {
            Ok<string, IpcError> account => await MeasureAsync(account.Value, cancellationToken),
            Fail<string, IpcError> fail => new Fail<DriveInfoView, IpcError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<DriveInfoView, IpcError>> MeasureAsync(string account, CancellationToken cancellationToken)
        => await provider.GetDriveInfoAsync(account, cancellationToken) switch
        {
            Ok<ProviderDriveInfo, ProviderError> info => new Ok<DriveInfoView, IpcError>(ViewOf(info.Value)),
            Fail<ProviderDriveInfo, ProviderError> fail => new Fail<DriveInfoView, IpcError>(new HandlerFailed(ProviderErrorMessages.Describe(fail.Error))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private static DriveInfoView ViewOf(ProviderDriveInfo info)
        => new(info.UsedBytes, info.RemainingBytes, info.TotalBytes, info.ItemCountEstimate.Match(count => (long?)count, () => null));
}
