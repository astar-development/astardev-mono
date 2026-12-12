using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoManager.Dashboard;

/// <summary>
/// The statistics dashboard: new files today, this week and this month, totals, tables by size, largest file, type and category, and charts of new files per day, size, type and category.
/// It refreshes on start, every <see cref="Interval"/>, on demand and whenever a filter changes, each time over a connection of its own that it closes again.
/// When a refresh fails the last figures stay on screen with the reason above them.
/// </summary>
/// <param name="create">Creates a new, unconnected IPC client.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats the numbers and sizes.</param>
/// <param name="time">Drives the interval.</param>
/// <param name="post">Runs an action on the UI thread.</param>
internal sealed partial class DashboardViewModel(Func<IIpcClient> create, LocalisationService localisation, CultureInfo culture, TimeProvider time, Action<Action> post) : ObservableObject
{
    /// <summary>How long between automatic refreshes.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    /// <summary>How many of the largest files to list.</summary>
    public const int LargestCount = 20;

    /// <summary>How many types and categories the charts show before folding the rest away.</summary>
    public const int ChartedCount = 10;

    private bool showingAccounts;
    private int latestRequest;

    private readonly AccountOption allAccounts = new(null, localisation.Get(PhotoManagerText.AllAccounts));

    /// <summary>What the dashboard is showing.</summary>
    [ObservableProperty]
    public partial DashboardState State { get; private set; } = DashboardState.Loading;

    /// <summary>The status above the figures: loading, or why the last refresh failed; empty once figures are shown.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = localisation.Get(PhotoManagerText.Loading);

    /// <summary>The accounts to choose from, all accounts first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AccountOption> Accounts { get; private set; } = [];

    /// <summary>The account the figures cover.</summary>
    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    /// <summary>Whether only image files are counted.</summary>
    [ObservableProperty]
    public partial bool ImagesOnly { get; set; }

    /// <summary>Files first seen today.</summary>
    [ObservableProperty]
    public partial string NewToday { get; private set; } = "–";

    /// <summary>Files first seen this week.</summary>
    [ObservableProperty]
    public partial string NewThisWeek { get; private set; } = "–";

    /// <summary>Files first seen this month.</summary>
    [ObservableProperty]
    public partial string NewThisMonth { get; private set; } = "–";

    /// <summary>How many files there are.</summary>
    [ObservableProperty]
    public partial string FileCount { get; private set; } = "–";

    /// <summary>Their total size.</summary>
    [ObservableProperty]
    public partial string TotalSize { get; private set; } = "–";

    /// <summary>Files per size band, largest band first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SizeBandRow> SizeBands { get; private set; } = [];

    /// <summary>The largest files, biggest first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<LargestFileRow> LargestFiles { get; private set; } = [];

    /// <summary>Files per extension, most first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CountRow> Types { get; private set; } = [];

    /// <summary>Files per category, most first, then the uncategorised.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CountRow> Categories { get; private set; } = [];

    /// <summary>The figures as the daemon last sent them.</summary>
    [ObservableProperty]
    public partial FileStatisticsView? Statistics { get; private set; }

    /// <summary>The colours the charts are drawn in; set it when the theme changes.</summary>
    [ObservableProperty]
    public partial ChartPalette Palette { get; set; } = ChartPalette.Light;

    /// <summary>New files on each of the last 30 days, oldest first.</summary>
    [ObservableProperty]
    public partial BarChart DailyChart { get; private set; } = BarChart.Empty(false, ChartPalette.Light);

    /// <summary>Files per size band, largest band first.</summary>
    [ObservableProperty]
    public partial BarChart SizeChart { get; private set; } = BarChart.Empty(true, ChartPalette.Light);

    /// <summary>Files of the commonest types, then every other type together.</summary>
    [ObservableProperty]
    public partial BarChart TypeChart { get; private set; } = BarChart.Empty(true, ChartPalette.Light);

    /// <summary>Files in the largest categories, then the uncategorised.</summary>
    [ObservableProperty]
    public partial BarChart CategoryChart { get; private set; } = BarChart.Empty(true, ChartPalette.Light);

    /// <summary>Refreshes now and then every <see cref="Interval"/>, or every <see cref="DaemonConnection.RetryInterval"/> while CloudSync is not running, until <paramref name="cancellationToken"/> is cancelled.</summary>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        try
        {
            do
            {
                timer.Period = await ReadAsync(cancellationToken) ? Interval : DaemonConnection.RetryInterval;
            }
            while (await timer.WaitForNextTickAsync(cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The app is closing.
        }
    }

    /// <summary>Reads the accounts and the statistics for the chosen filters and shows them; an answer that arrives after a newer refresh started is dropped.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public Task RefreshAsync(CancellationToken cancellationToken) => ReadAsync(cancellationToken);

    // True when the Daemon answered, so the caller knows whether to try again soon.
    private async Task<bool> ReadAsync(CancellationToken cancellationToken)
    {
        var request = Interlocked.Increment(ref latestRequest);
        var query = new GetFileStatistics(SelectedAccount?.Id, ImagesOnly, LargestCount);
        var opened = await DaemonConnection.OpenAsync(create, cancellationToken);
        if (opened is not Ok<IIpcClient, IpcError> connected)
        {
            post(() => Fail(localisation.Get(PhotoManagerText.Unavailable)));
            return false;
        }

        await using var client = connected.Value;
        var accounts = await client.QueryAsync(new GetAccounts(), cancellationToken);
        var statistics = await client.QueryAsync(query, cancellationToken);
        post(() =>
        {
            if (request != Volatile.Read(ref latestRequest)) return;

            if (accounts is Ok<AccountsView, IpcError> listed) ShowAccounts(listed.Value);

            switch (statistics)
            {
                case Ok<FileStatisticsView, IpcError> read:
                    Show(read.Value);
                    break;
                case Fail<FileStatisticsView, IpcError> failed:
                    Fail(Reason(failed.Error));
                    break;
            }
        });

        return true;
    }

    partial void OnSelectedAccountChanged(AccountOption? oldValue, AccountOption? newValue)
    {
        if (!showingAccounts && newValue is not null && oldValue?.Id != newValue.Id) RefreshCommand.Execute(null);
    }

    partial void OnImagesOnlyChanged(bool value) => RefreshCommand.Execute(null);

    partial void OnPaletteChanged(ChartPalette value) => DrawCharts();

    private void ShowAccounts(AccountsView view)
    {
        var chosen = SelectedAccount?.Id;
        var options = new List<AccountOption> { allAccounts };
        options.AddRange(view.Accounts.OrderBy(account => account.DisplayName, StringComparer.OrdinalIgnoreCase).Select(account => new AccountOption(account.Id, account.DisplayName)));
        Accounts = options;
        var keep = options.FirstOrDefault(option => option.Id == chosen) ?? allAccounts;
        if (ReferenceEquals(SelectedAccount, keep)) return;

        showingAccounts = true;
        SelectedAccount = keep;
        showingAccounts = false;
    }

    private void Show(FileStatisticsView view)
    {
        Statistics = view;
        NewToday = Count(view.NewFiles.Today);
        NewThisWeek = Count(view.NewFiles.ThisWeek);
        NewThisMonth = Count(view.NewFiles.ThisMonth);
        FileCount = Count(view.FileCount);
        TotalSize = Size(view.TotalBytes);
        SizeBands = [.. view.SizeBands.Select(band => new SizeBandRow(BandLabel(band), Count(band.FileCount), Size(band.TotalBytes)))];
        LargestFiles = [.. view.LargestFiles.Select(file => new LargestFileRow(Path.GetFileName(file.Path), Path.GetDirectoryName(file.Path) ?? string.Empty, file.AccountName, Size(file.Size)))];
        Types = [.. view.Types.Select(type => new CountRow(TypeName(type.Extension), Count(type.FileCount), Size(type.TotalBytes)))];
        Categories = [.. view.Categories.Select(category => new CountRow(category.Name, Count(category.FileCount), string.Empty)), new CountRow(localisation.Get(PhotoManagerText.Uncategorised), Count(view.UncategorisedCount), string.Empty)];
        DrawCharts();
        State = DashboardState.Ready;
        MessageText = string.Empty;
    }

    private void DrawCharts()
    {
        if (Statistics is not { } view)
        {
            DailyChart = BarChart.Empty(false, Palette);
            SizeChart = BarChart.Empty(true, Palette);
            TypeChart = BarChart.Empty(true, Palette);
            CategoryChart = BarChart.Empty(true, Palette);
            return;
        }

        DailyChart = Chart(false, view.NewFilesByDay.Select(day => new ChartBar(day.Day.ToString("d MMM", culture), day.FileCount)));
        SizeChart = Chart(true, view.SizeBands.Select(band => new ChartBar(BandLabel(band), band.FileCount)));
        TypeChart = Chart(true, TypeBars(view));
        CategoryChart = Chart(true, [.. view.Categories.Take(ChartedCount).Select(category => new ChartBar(category.Name, category.FileCount)), new ChartBar(localisation.Get(PhotoManagerText.Uncategorised), view.UncategorisedCount)]);
    }

    private IEnumerable<ChartBar> TypeBars(FileStatisticsView view)
    {
        var charted = view.Types.Take(ChartedCount).Select(type => new ChartBar(TypeName(type.Extension), type.FileCount)).ToList();
        var other = view.FileCount - charted.Sum(bar => bar.Value);

        return other > 0 ? [.. charted, new ChartBar(localisation.Get(PhotoManagerText.OtherTypes), other)] : charted;
    }

    private BarChart Chart(bool horizontal, IEnumerable<ChartBar> bars) => new([.. bars], horizontal, Palette, Count);

    private string TypeName(string extension) => extension.Length == 0 ? localisation.Get(PhotoManagerText.NoExtension) : extension;

    private void Fail(string message)
    {
        State = DashboardState.Unavailable;
        MessageText = message;
    }

    private string BandLabel(SizeBandView band) => (band.MinimumBytes, band.MaximumBytes) switch
    {
        (_, null) => localisation.Format(PhotoManagerText.SizeAndOver, ("size", Size(band.MinimumBytes))),
        (0, { } maximum) => localisation.Format(PhotoManagerText.SizeUnder, ("size", Size(maximum))),
        (var minimum, { } maximum) => localisation.Format(PhotoManagerText.SizeRange, ("from", Size(minimum)), ("to", Size(maximum)))
    };

    private string Reason(IpcError error) => localisation.Format(PhotoManagerText.StatisticsFailed, ("reason", error switch
    {
        HandlerFailed failed => failed.Message,
        ConnectionFailed failed => failed.Reason,
        ConnectionLost lost => lost.Reason,
        _ => localisation.Get(PhotoManagerText.Unavailable)
    }));

    private string Count(long value) => value.ToString("N0", culture);

    private string Size(long bytes) => ByteSize.Format(bytes, culture);
}
