using System.Collections.ObjectModel;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.CloudSync.Presentation.Diagnostics;

/// <summary>
/// The Metrics screen: for each instrument the daemon sampled in the last hour, its current value and its recent history. The daemon keeps the samples across restarts, so the history spans daemon runs.
/// Samples load each time the screen is opened and whenever <see cref="RefreshCommand"/> runs.
/// </summary>
internal sealed partial class MetricsViewModel : ViewModelBase, IScreen
{
    private const int HistoryLength = 20;
    private static readonly TimeSpan historyPeriod = TimeSpan.FromHours(1);

    private readonly ILocalisationService localisation;
    private readonly Func<IIpcClient> createClient;
    private readonly TimeProvider time;
    private readonly ICultureService culture;

    /// <summary>Creates the screen with no instruments until the first refresh.</summary>
    /// <param name="localisation">Supplies every text.</param>
    /// <param name="createClient">Creates a fresh client per refresh; one client is one connection.</param>
    /// <param name="time">The clock the history period is measured from.</param>
    /// <param name="culture">Formats every value.</param>
    public MetricsViewModel(ILocalisationService localisation, Func<IIpcClient> createClient, TimeProvider time, ICultureService culture)
    {
        this.culture = culture;
        this.localisation = localisation;
        this.createClient = createClient;
        this.time = time;
        RefreshCommand = new AsyncRelayCommand(RefreshAsync);
    }

    /// <inheritdoc/>
    public ScreenId Id => ScreenId.Metrics;

    /// <inheritdoc/>
    public string Title => localisation.Get(MetricsText.Title);

    /// <inheritdoc/>
    public string Glyph => localisation.Get(MetricsText.Glyph);

    /// <summary>One row per instrument sampled in the last hour, ordered by name.</summary>
    public ObservableCollection<MetricRowViewModel> Rows { get; } = [];

    /// <summary>True when the last refresh found no samples, so the screen shows the "no samples" text.</summary>
    public bool IsEmpty => Rows.Count == 0;

    /// <summary>Why the last refresh failed, worded for the user. <see langword="null"/> after a refresh that worked.</summary>
    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    /// <summary>Reads the samples again.</summary>
    public IAsyncRelayCommand RefreshCommand { get; }

    /// <summary>Label of the refresh button.</summary>
    public string RefreshText => localisation.Get(MetricsText.Refresh);

    /// <summary>Text shown when no sample exists.</summary>
    public string EmptyText => localisation.Get(MetricsText.Empty);

    /// <inheritdoc/>
    public void OnNavigatedTo(string? targetId) => RefreshCommand.Execute(null);

    /// <summary>Reads the last hour of samples from the daemon. A failure keeps the rows shown and lands in <see cref="ErrorMessage"/>.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        await using var client = createClient();

        Show(await ConnectAsync(client, cancellationToken).BindAsync(_ => ListAsync(client, cancellationToken)));
    }

    private static async Task<Result<Unit, ConnectFailure>> ConnectAsync(IIpcClient client, CancellationToken cancellationToken)
        => await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From);

    private async Task<Result<MetricsView, ConnectFailure>> ListAsync(IIpcClient client, CancellationToken cancellationToken)
        => await client.QueryAsync(new GetMetrics(time.GetUtcNow() - historyPeriod), cancellationToken).MapErrorAsync(ConnectFailure.From);

    private void Show(Result<MetricsView, ConnectFailure> result)
    {
        switch (result)
        {
            case Ok<MetricsView, ConnectFailure> ok:
                Rows.Clear();
                foreach (var row in ok.Value.Samples.GroupBy(sample => sample.Name).OrderBy(group => group.Key, StringComparer.Ordinal).Select(Row)) Rows.Add(row);
                OnPropertyChanged(nameof(IsEmpty));
                ErrorMessage = null;
                break;
            case Fail<MetricsView, ConnectFailure> fail:
                ErrorMessage = fail.Error.Message;
                break;
        }
    }

    private MetricRowViewModel Row(IGrouping<string, MetricSampleView> samples)
    {
        var newestFirst = samples.OrderByDescending(sample => sample.TimestampUtc).ToList();

        return new MetricRowViewModel(samples.Key, localisation.Format(MetricsText.Row_Current, ("value", culture.FormatDecimal(newestFirst[0].Value)), ("unit", newestFirst[0].Unit)), string.Join(' ', newestFirst.Take(HistoryLength).Reverse().Select(sample => culture.FormatDecimal(sample.Value))));
    }
}
