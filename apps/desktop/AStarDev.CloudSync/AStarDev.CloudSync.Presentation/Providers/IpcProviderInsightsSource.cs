using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Providers;

/// <summary>Each account's own last sync, storage and activity, as the daemon last reported them.</summary>
/// <param name="source">Holds what the daemon reported at the last refresh.</param>
/// <param name="localisation">Supplies the texts.</param>
/// <param name="culture">Formats times and numbers.</param>
internal sealed class IpcProviderInsightsSource(IpcProvidersSource source, ILocalisationService localisation, ICultureService culture) : IProviderInsightsSource
{
    /// <inheritdoc/>
    public Task<Result<Unit, IpcError>> RefreshAsync(CancellationToken cancellationToken) => source.RefreshAsync(cancellationToken);

    /// <inheritdoc/>
    /// <remarks>An account the daemon has not reported yet shows as last synced none yet, storage unavailable and no activity.</remarks>
    public ProviderInsights Describe(AccountView account)
    {
        var figures = source.Current.Accounts.Where(candidate => candidate.AccountId == account.Id).Concat([new ProviderInsightsView(account.Id, null, null, null, 0, 0)]).First();

        return new ProviderInsights(HealthOf(figures), LastSync(figures), Storage(figures), Activity(figures));
    }

    private static ProviderHealth HealthOf(ProviderInsightsView figures) => figures.Failed > 0 ? ProviderHealth.Warning : ProviderHealth.Healthy;

    private string LastSync(ProviderInsightsView figures)
        => localisation.Format(ProvidersText.Card_LastSync, ("time", figures.LastSyncUtc is { } synced ? culture.FormatMoment(synced) : localisation.Get(CommonText.NoneYet)));

    private string Storage(ProviderInsightsView figures)
        => figures is { StorageUsedBytes: { } used, StorageTotalBytes: { } total }
            ? localisation.Format(ProvidersText.Card_Storage, ("used", culture.FormatBytes(used)), ("total", culture.FormatBytes(total)))
            : localisation.Format(ProvidersText.Card_Storage_Unavailable, ("state", localisation.Get(CommonText.Unavailable)));

    private string Activity(ProviderInsightsView figures)
        => localisation.Format(ProvidersText.Card_Activity, ("pending", figures.Pending), ("failed", figures.Failed), ("completed", figures.Completed));
}
