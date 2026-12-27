using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Cleanup;
using AStarDev.PhotoAndFileManager.Daemon;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Storage;

/// <summary>One reason's part of an account's bar.</summary>
/// <param name="Reason">Why the space could be saved.</param>
/// <param name="Name">The reason, ready to show.</param>
/// <param name="Width">Its width in the bar, in pixels.</param>
/// <param name="Opacity">How strongly it is drawn in the theme's accent colour, so each reason has a shade of its own.</param>
/// <param name="Text">Its size and share, ready to show and to read aloud.</param>
internal sealed record StorageSegment(SavingReason Reason, string Name, double Width, double Opacity, string Text);

/// <summary>One account's row of the storage report, or the all-accounts total.</summary>
/// <param name="Name">The account, or "All accounts".</param>
/// <param name="UsedText">Storage used at the provider; "unknown" when the provider could not say.</param>
/// <param name="TotalText">Storage allowed at the provider; "unknown" when the provider could not say.</param>
/// <param name="ReclaimableText">The space that could be saved.</param>
/// <param name="ShareText">The space that could be saved as a share of the storage used; empty when that is unknown.</param>
/// <param name="ElsewhereText">Duplicates kept in another account; empty when none.</param>
/// <param name="Segments">The stacked bar, by reason.</param>
/// <param name="Savings">The figures behind the row.</param>
/// <param name="UsedBytes">Storage used at the provider; none when unknown.</param>
/// <param name="TotalBytes">Storage allowed at the provider; none when unknown.</param>
internal sealed record StorageRow(
    string Name,
    string UsedText,
    string TotalText,
    string ReclaimableText,
    string ShareText,
    string ElsewhereText,
    IReadOnlyList<StorageSegment> Segments,
    AccountSavings Savings,
    long? UsedBytes,
    long? TotalBytes);

/// <summary>
/// The storage report: for each account, the storage used and allowed (from CloudSync's <see cref="GetProviders"/>) beside the space that removing
/// duplicates and clutter would save, as figures and a stacked bar by reason, with an all-accounts total. Exports as CSV. Nothing is deleted.
/// </summary>
/// <param name="create">Makes a client for the CloudSync daemon.</param>
/// <param name="savings">Works out the space that could be saved.</param>
/// <param name="saveFilePicker">Asks where to save the CSV.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats numbers.</param>
internal sealed partial class StorageReportViewModel(
    Func<IIpcClient> create,
    StorageSavings savings,
    ISaveFilePicker saveFilePicker,
    LocalisationService localisation,
    CultureInfo culture) : ObservableObject
{
    /// <summary>The width of the widest bar, in pixels; the account that could save the most fills it.</summary>
    public const double BarWidth = 320;

    private static readonly SavingReason[] Reasons = Enum.GetValues<SavingReason>();

    /// <summary>The accounts, by name, then the all-accounts total.</summary>
    public ObservableCollection<StorageRow> Rows { get; } = [];

    /// <summary>The reasons with their shades, for the bar's key.</summary>
    public IReadOnlyList<StorageSegment> Legend { get; } = [.. Reasons.Select(reason => new StorageSegment(reason, ReasonName(localisation, reason), 14, Shade(reason), ReasonName(localisation, reason)))];

    /// <summary>Why the report is empty or could not be read or saved; empty otherwise.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>Reads the accounts, their storage and the savings again.</summary>
    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var (accounts, insights) = await AccountsAsync(cancellationToken);
        var read = await savings.CalculateAsync(CleanupThresholds.Default, cancellationToken);
        Rows.Clear();
        if (read is Fail<IReadOnlyList<AccountSavings>, string> failed)
        {
            MessageText = localisation.Format(PhotoManagerText.StorageFailed, ("reason", failed.Error));
            return;
        }

        var found = ((Ok<IReadOnlyList<AccountSavings>, string>)read).Value.ToDictionary(account => account.AccountId);
        var all = accounts.Select(account => found.GetValueOrDefault(account.Id) ?? new AccountSavings(account.Id, account.DisplayName, new Dictionary<SavingReason, SavingAmount>(), SavingAmount.None))
            .Concat(found.Values.Where(account => accounts.All(known => known.Id != account.AccountId)))
            .OrderBy(account => account.AccountName, StringComparer.CurrentCultureIgnoreCase).ToList();
        var widest = Math.Max(1, all.Select(account => account.Total.Bytes).DefaultIfEmpty().Max());
        foreach (var account in all)
        {
            var insight = insights.GetValueOrDefault(account.AccountId);
            Rows.Add(Row(account.AccountName, account, insight?.StorageUsedBytes, insight?.StorageTotalBytes, widest));
        }

        var total = Total(all);
        var known = all.Select(account => insights.GetValueOrDefault(account.AccountId)).ToList();
        var everyQuota = known.Count > 0 && known.All(insight => insight?.StorageUsedBytes is not null);
        Rows.Add(Row(
            localisation.Get(PhotoManagerText.AllAccounts),
            total,
            everyQuota ? known.Sum(insight => insight!.StorageUsedBytes) : null,
            everyQuota ? known.Sum(insight => insight!.StorageTotalBytes) : null,
            Math.Max(widest, total.Total.Bytes)));
        MessageText = all.Count == 0 ? localisation.Get(PhotoManagerText.StorageEmpty) : string.Empty;
    }

    /// <summary>Saves the report as CSV, sizes in bytes.</summary>
    [RelayCommand]
    private async Task ExportAsync(CancellationToken cancellationToken)
    {
        if (await saveFilePicker.PickSaveFileAsync(localisation.Get(PhotoManagerText.StorageExportTitle), "storage-report.csv", cancellationToken) is not { } path) return;

        try
        {
            await File.WriteAllTextAsync(path, Csv(), Encoding.UTF8, cancellationToken);
            MessageText = localisation.Format(PhotoManagerText.StorageExported, ("path", path));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageText = localisation.Format(PhotoManagerText.StorageFailed, ("reason", exception.Message));
        }
    }

    /// <summary>The report as CSV: one line per account and the total, sizes in bytes; unknown storage is left empty.</summary>
    internal string Csv()
    {
        var csv = new StringBuilder();
        _ = csv.AppendLine(string.Join(',', ["Account", "UsedBytes", "TotalBytes", "ReclaimableBytes", .. Reasons.Select(reason => $"{reason}Bytes"), "AlsoInAnotherAccountBytes"]));
        foreach (var row in Rows)
        {
            string[] fields =
            [
                Quote(row.Name), row.UsedBytes is { } used ? Invariant(used) : string.Empty, row.TotalBytes is { } total ? Invariant(total) : string.Empty, Invariant(row.Savings.Total.Bytes),
                .. Reasons.Select(reason => Invariant(row.Savings.ByReason.GetValueOrDefault(reason, SavingAmount.None).Bytes)),
                Invariant(row.Savings.AlsoInAnotherAccount.Bytes)
            ];
            _ = csv.AppendLine(string.Join(',', fields));
        }

        return csv.ToString();
    }

    private async Task<(IReadOnlyList<AccountView> Accounts, IReadOnlyDictionary<Guid, ProviderInsightsView> Insights)> AccountsAsync(CancellationToken cancellationToken)
    {
        // Without the daemon the report still shows the savings; the storage is unknown.
        if (await DaemonConnection.OpenAsync(create, cancellationToken) is not Ok<IIpcClient, IpcError> connected) return ([], new Dictionary<Guid, ProviderInsightsView>());

        await using var client = connected.Value;
        IReadOnlyList<AccountView> accounts = await client.QueryAsync(new GetAccounts(), cancellationToken) is Ok<AccountsView, IpcError> listed ? listed.Value.Accounts : [];
        var insights = await client.QueryAsync(new GetProviders(), cancellationToken) is Ok<ProvidersView, IpcError> providers
            ? providers.Value.Accounts.ToDictionary(account => account.AccountId)
            : [];

        return (accounts, insights);
    }

    private StorageRow Row(string name, AccountSavings account, long? used, long? total, long widest)
    {
        var segments = Reasons.Where(reason => account.ByReason.ContainsKey(reason)).Select(reason =>
        {
            var bytes = account.ByReason[reason].Bytes;

            return new StorageSegment(reason, ReasonName(localisation, reason), BarWidth * bytes / widest, Shade(reason), $"{ReasonName(localisation, reason)}: {Size(bytes)}");
        }).ToList();
        var unknown = localisation.Get(PhotoManagerText.StorageUnknown);
        return new StorageRow(
            name,
            used is { } u ? Size(u) : unknown,
            total is { } t ? Size(t) : unknown,
            Size(account.Total.Bytes),
            used is > 0 ? (account.Total.Bytes / (double)used.Value).ToString("P1", culture) : string.Empty,
            account.AlsoInAnotherAccount.Files == 0 ? string.Empty : localisation.Format(PhotoManagerText.StorageElsewhere, ("size", Size(account.AlsoInAnotherAccount.Bytes))),
            segments,
            account,
            used,
            total);
    }

    private static AccountSavings Total(IReadOnlyList<AccountSavings> accounts)
        => new(
            Guid.Empty,
            string.Empty,
            Reasons.Where(reason => accounts.Any(account => account.ByReason.ContainsKey(reason))).ToDictionary(
                reason => reason,
                reason => new SavingAmount(
                    accounts.Sum(account => account.ByReason.GetValueOrDefault(reason, SavingAmount.None).Files),
                    accounts.Sum(account => account.ByReason.GetValueOrDefault(reason, SavingAmount.None).Bytes))),
            new SavingAmount(accounts.Sum(account => account.AlsoInAnotherAccount.Files), accounts.Sum(account => account.AlsoInAnotherAccount.Bytes)));

    private string Size(long bytes) => bytes switch
    {
        >= 1L << 30 => $"{(bytes / (double)(1L << 30)).ToString("N1", culture)} GB",
        >= 1L << 20 => $"{(bytes / (double)(1L << 20)).ToString("N1", culture)} MB",
        _ => $"{(bytes / 1024d).ToString("N0", culture)} KB"
    };

    private static double Shade(SavingReason reason) => 1.0 - ((int)reason * 0.14);

    private static string ReasonName(LocalisationService localisation, SavingReason reason) => localisation.Get(reason switch
    {
        SavingReason.ExactDuplicates => PhotoManagerText.StorageExact,
        SavingReason.SimilarShots => PhotoManagerText.StorageSimilar,
        SavingReason.Bursts => PhotoManagerText.StorageBursts,
        SavingReason.Screenshots => PhotoManagerText.StorageScreenshots,
        SavingReason.Blurry => PhotoManagerText.StorageBlurry,
        _ => PhotoManagerText.StorageLargeVideos
    });

    private static string Invariant(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Quote(string text) => text.Contains(',', StringComparison.Ordinal) || text.Contains('"', StringComparison.Ordinal) ? $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : text;
}
