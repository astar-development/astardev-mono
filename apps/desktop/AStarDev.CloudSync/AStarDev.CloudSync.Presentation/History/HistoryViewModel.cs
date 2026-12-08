using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Operations;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.Presentation.History;

/// <summary>The History screen: what happened. Lists the completed and failed operations the daemon reports, newest first.</summary>
internal sealed class HistoryViewModel : OperationListViewModel, IScreen
{
    private readonly ICultureService culture;
    private readonly ILocalisationService localisation;
    private readonly Func<IIpcClient> createClient;
    private readonly ExportCommand exporter;
    private CancellationTokenSource? refresh;
    private string? errorMessage;

    /// <summary>Creates the screen with its filters and no operations; they load each time the screen is navigated to.</summary>
    /// <param name="localisation">Supplies every text.</param>
    /// <param name="culture">Formats every date, time and number.</param>
    /// <param name="createClient">Creates a fresh client per refresh; one client is one connection.</param>
    /// <param name="exporter">Saves the export the Export button asks for.</param>
    public HistoryViewModel(ILocalisationService localisation, ICultureService culture, Func<IIpcClient> createClient, ExportCommand exporter)
        : base(localisation, culture, [OperationStatus.Completed, OperationStatus.Failed], true)
    {
        this.culture = culture;
        this.localisation = localisation;
        this.createClient = createClient;
        this.exporter = exporter;
        CanExport = true;
        Export = new AsyncRelayCommand(ExportAsync);
    }

    /// <inheritdoc/>
    public ScreenId Id => ScreenId.History;

    /// <inheritdoc/>
    public string Title => localisation.Get(HistoryText.Title);

    /// <inheritdoc/>
    public string Glyph => localisation.Get(HistoryText.Glyph);

    /// <summary>Why the last refresh failed, worded for the user. <see langword="null"/> after a refresh that worked.</summary>
    public string? ErrorMessage
    {
        get => errorMessage;
        private set => SetProperty(ref errorMessage, value);
    }

    /// <summary>Starts reloading the operations from the daemon, replacing a refresh still running, then opens the operation named by <paramref name="targetId"/> once it is listed.</summary>
    /// <param name="targetId">An operation id as text, as given by a deep link; null or unknown opens nothing.</param>
    public override void OnNavigatedTo(string? targetId)
    {
        refresh?.Cancel();
        refresh = new CancellationTokenSource();
        _ = RefreshAndOpenAsync(targetId, refresh.Token);
    }

    /// <summary>Asks the daemon for every completed and failed operation and shows them. A failure keeps the list as it was and lands in <see cref="ErrorMessage"/>.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and leaves the list as it was.</param>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await using var client = createClient();

        switch (await ListAsync(client, cancellationToken))
        {
            case Ok<HistoryView, ConnectFailure> ok:
                Load([.. ok.Value.Entries.Select(HistoryEntries.ToEntry)]);
                ErrorMessage = null;
                break;
            case Fail<HistoryView, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }
    }

    /// <summary>Saves the operations the current filters leave to a file the user chooses. A failure lands in <see cref="ErrorMessage"/>; a dismissed dialog changes nothing.</summary>
    /// <param name="cancellationToken">Cancelling abandons the dialog or the write and surfaces as <see cref="OperationCanceledException"/>.</param>
    public async Task ExportAsync(CancellationToken cancellationToken)
        => ErrorMessage = await exporter.RunAsync(new ExportHistory(CurrentFilter()), localisation.Get(HistoryText.ExportFileName), cancellationToken).MatchAsync(_ => (string?)null, fail => fail.Message);

    private GetHistory CurrentFilter()
        => new(SelectedProvider.Value, SelectedType.Value, SelectedStatus.Value, DateFrom is { } from ? StartOfDay(from) : null, DateTo is { } to ? StartOfDay(to.AddDays(1)).AddTicks(-1) : null, PathText);

    // The dates are picked as the local days the list shows; the daemon compares in UTC.
    private DateTimeOffset StartOfDay(DateTime day)
    {
        var midnight = DateTime.SpecifyKind(day.Date, DateTimeKind.Unspecified);

        return new DateTimeOffset(midnight, culture.TimeZone.GetUtcOffset(midnight)).ToUniversalTime();
    }

    private async Task RefreshAndOpenAsync(string? targetId, CancellationToken cancellationToken)
    {
        await RefreshAsync(cancellationToken);
        base.OnNavigatedTo(targetId);
    }

    private static async Task<Result<HistoryView, ConnectFailure>> ListAsync(IIpcClient client, CancellationToken cancellationToken)
        => await client.ConnectAsync(cancellationToken).BindAsync(_ => client.QueryAsync(new GetHistory(), cancellationToken)).MapErrorAsync(ConnectFailure.From);
}
