using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Application;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.Photos;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoManager.Duplicates;

/// <summary>One kind of duplicates the review can show.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Name">The name shown in the picker.</param>
internal sealed record DuplicateKindOption(DuplicateKind Kind, string Name);

/// <summary>One photo of a set under review, with the details that tell copies apart.</summary>
/// <param name="tile">The photo and its thumbnail.</param>
/// <param name="resolution">Its width and height, or "Unknown".</param>
/// <param name="size">Its file size.</param>
/// <param name="date">When it was taken, or "Unknown".</param>
/// <param name="path">Its absolute path.</param>
/// <param name="account">The account that holds it.</param>
internal sealed partial class ReviewPhoto(PhotoTile tile, string resolution, string size, string date, string path, string account) : ObservableObject
{
    /// <summary>The photo and its thumbnail.</summary>
    public PhotoTile Tile { get; } = tile;

    /// <summary>Its width and height, or "Unknown".</summary>
    public string Resolution { get; } = resolution;

    /// <summary>Its file size.</summary>
    public string Size { get; } = size;

    /// <summary>When it was taken, or "Unknown".</summary>
    public string Date { get; } = date;

    /// <summary>Its absolute path.</summary>
    public string Path { get; } = path;

    /// <summary>The account that holds it.</summary>
    public string Account { get; } = account;

    /// <summary>Whether it is the set's keeper.</summary>
    [ObservableProperty]
    public partial bool IsKeeper { get; set; }
}

/// <summary>One set under review: its photos side by side, the keeper and why, and whether the user marked it not duplicates.</summary>
internal sealed partial class ReviewSetViewModel : ObservableObject
{
    private readonly LocalisationService localisation;

    /// <summary>Shows <paramref name="set"/>.</summary>
    /// <param name="set">The set and its keeper.</param>
    /// <param name="photos">Its photos, in the set's order.</param>
    /// <param name="wastedText">The space it wastes.</param>
    /// <param name="localisation">The texts.</param>
    public ReviewSetViewModel(ReviewSet set, IReadOnlyList<ReviewPhoto> photos, string wastedText, LocalisationService localisation)
    {
        (Photos, WastedText, this.localisation) = (photos, wastedText, localisation);
        Apply(set);
    }

    /// <summary>The set as last read or changed.</summary>
    [ObservableProperty]
    public partial ReviewSet Set { get; private set; }

    /// <summary>The photos side by side.</summary>
    public IReadOnlyList<ReviewPhoto> Photos { get; }

    /// <summary>The space the set wastes.</summary>
    public string WastedText { get; }

    /// <summary>Which photo is kept and why.</summary>
    [ObservableProperty]
    public partial string KeeperText { get; private set; }

    /// <summary>Whether the user marked the set not duplicates.</summary>
    [ObservableProperty]
    public partial bool NotDuplicates { get; private set; }

    /// <summary>The label of the button that marks the set not duplicates, or duplicates again.</summary>
    [ObservableProperty]
    public partial string ToggleText { get; private set; }

    /// <summary>Shows the set's latest keeper and mark.</summary>
    [MemberNotNull(nameof(Set), nameof(KeeperText), nameof(ToggleText))]
    public void Apply(ReviewSet set)
    {
        Set = set;
        foreach (var photo in Photos) photo.IsKeeper = photo.Tile.ItemId == set.Keeper.ItemId;
        KeeperText = localisation.Format(PhotoManagerText.DuplicatesKeeper, ("name", Photos.First(photo => photo.IsKeeper).Tile.Name), ("reason", localisation.Get(ReasonText(set.Reason))));
        NotDuplicates = set.NotDuplicates;
        ToggleText = localisation.Get(set.NotDuplicates ? PhotoManagerText.DuplicatesAreDuplicates : PhotoManagerText.DuplicatesNotDuplicates);
    }

    private static LocalisationKey ReasonText(KeeperReason reason) => reason switch
    {
        KeeperReason.Sharpest => PhotoManagerText.KeeperReasonSharpest,
        KeeperReason.HighestResolution => PhotoManagerText.KeeperReasonHighestResolution,
        KeeperReason.OriginalDate => PhotoManagerText.KeeperReasonOriginalDate,
        KeeperReason.LargestFile => PhotoManagerText.KeeperReasonLargestFile,
        KeeperReason.NotInDownloadsFolder => PhotoManagerText.KeeperReasonNotInDownloadsFolder,
        KeeperReason.EarliestTaken => PhotoManagerText.KeeperReasonEarliestTaken,
        KeeperReason.ShortestPath => PhotoManagerText.KeeperReasonShortestPath,
        KeeperReason.FirstPath => PhotoManagerText.KeeperReasonFirstPath,
        _ => PhotoManagerText.KeeperReasonChosenByUser
    };
}

/// <summary>
/// The duplicate review screen: exact copies, similar photos or bursts, narrowed to an account and a folder, most wasted space first, one page at a time as the list scrolls.
/// Each set shows its photos side by side with the suggested keeper and why; the user can keep another photo or mark the set not duplicates, and both are remembered.
/// A set marked not duplicates stays in view, marked, until the next refresh, and leaves the totals at once.
/// The removal list export shows how many photos and bytes it names before asking where to save it, as CSV or JSON; it never moves or deletes a photo.
/// </summary>
/// <param name="review">Reads the sets and keeps the decisions.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats dates, numbers and sizes.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
/// <param name="saveFilePicker">Asks where to save the removal list.</param>
/// <param name="pageSize">How many sets one page holds.</param>
internal sealed partial class DuplicateReviewViewModel(
    DuplicateReview review,
    ThumbnailCache thumbnails,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post,
    ISaveFilePicker saveFilePicker,
    int pageSize = DuplicateReviewViewModel.DefaultPageSize) : ObservableObject
{
    /// <summary>How many sets one page holds unless told otherwise.</summary>
    public const int DefaultPageSize = 20;

    private readonly AccountOption allAccounts = new(null, localisation.Get(PhotoManagerText.AllAccounts));
    private bool loading;
    private bool showingAccounts;
    private int generation;
    private ReviewTotals? totals;
    private RemovalList? removals;

    /// <summary>The kinds of duplicates to choose from.</summary>
    public IReadOnlyList<DuplicateKindOption> Kinds { get; } =
    [
        new(DuplicateKind.Exact, localisation.Get(PhotoManagerText.DuplicateKindExact)),
        new(DuplicateKind.Similar, localisation.Get(PhotoManagerText.DuplicateKindSimilar)),
        new(DuplicateKind.Burst, localisation.Get(PhotoManagerText.DuplicateKindBurst))
    ];

    /// <summary>The kind shown; exact copies until the user picks another.</summary>
    [ObservableProperty]
    public partial DuplicateKindOption? SelectedKind { get; set; }

    /// <summary>The accounts to choose from, all accounts first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AccountOption> Accounts { get; private set; } = [];

    /// <summary>The account the sets must have a photo in.</summary>
    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    /// <summary>Text a folder of one of the set's photos must contain; empty for any folder.</summary>
    [ObservableProperty]
    public partial string FolderFilter { get; set; } = string.Empty;

    /// <summary>Whether sets marked not duplicates are listed too, so the mark can be undone.</summary>
    [ObservableProperty]
    public partial bool ShowNotDuplicates { get; set; }

    /// <summary>The sets loaded so far, most wasted space first.</summary>
    public ObservableCollection<ReviewSetViewModel> Sets { get; } = [];

    /// <summary>Whether there may be sets beyond those loaded.</summary>
    [ObservableProperty]
    public partial bool HasMore { get; private set; } = true;

    /// <summary>How many sets there are, how many photos could go and the space they waste, leaving out sets marked not duplicates.</summary>
    [ObservableProperty]
    public partial string TotalsText { get; private set; } = string.Empty;

    /// <summary>How many photos are not hashed yet, so are in no set; empty when none.</summary>
    [ObservableProperty]
    public partial string NotHashedText { get; private set; } = string.Empty;

    /// <summary>That there are no duplicates, or why they could not be loaded or a decision saved; empty otherwise.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>Whether the removal list is read and waits for the user to save or cancel it.</summary>
    [ObservableProperty]
    public partial bool ExportReady { get; private set; }

    /// <summary>How many photos and bytes the removal list names, where it was saved, or why it could not be read or saved; empty otherwise.</summary>
    [ObservableProperty]
    public partial string ExportText { get; private set; } = string.Empty;

    private DuplicateKind Kind => SelectedKind?.Kind ?? DuplicateKind.Exact;

    private ReviewFilter Filter => new(SelectedAccount?.Id, FolderFilter, ShowNotDuplicates);

    /// <summary>Loads the thumbnails of a set that came into view.</summary>
    /// <param name="set">The set now in view.</param>
    public void ShowThumbnails(ReviewSetViewModel set)
    {
        foreach (var photo in set.Photos) _ = photo.Tile.ShowThumbnailAsync(thumbnails, images, post);
    }

    /// <summary>Stops loading the thumbnails of a set that scrolled out of view and lets go of them.</summary>
    /// <param name="set">The set no longer in view.</param>
    public static void HideThumbnails(ReviewSetViewModel set)
    {
        foreach (var photo in set.Photos) photo.Tile.Release();
    }

    /// <summary>Reads the accounts, the totals and the first page again for the chosen kind and filters; an answer that arrives after a newer refresh started is dropped.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var started = ++generation;
        (loading, HasMore, totals, TotalsText, NotHashedText, MessageText) = (false, true, null, string.Empty, string.Empty, string.Empty);
        foreach (var set in Sets) HideThumbnails(set);
        Sets.Clear();
        var (kind, filter) = (Kind, Filter);
        var accounts = await review.AccountsAsync(cancellationToken);
        var read = await review.TotalsAsync(kind, filter, cancellationToken);
        if (started != generation) return;

        _ = accounts.Tap(ShowAccounts);
        _ = read.Tap(ShowTotals, reason => MessageText = localisation.Format(PhotoManagerText.DuplicatesFailed, ("reason", reason)));
        await LoadMoreAsync(cancellationToken);
    }

    [RelayCommand]
    private async Task LoadMoreAsync(CancellationToken cancellationToken)
    {
        if (loading || !HasMore) return;

        loading = true;
        var started = generation;
        try
        {
            var page = await review.PageAsync(Kind, Filter, Sets.Count == 0 ? null : Sets[^1].Set, pageSize, cancellationToken);
            if (started != generation) return;

            _ = page.Tap(
                sets =>
                {
                    foreach (var set in sets) Sets.Add(Describe(set));
                    HasMore = sets.Count == pageSize;
                    MessageText = Sets.Count == 0 ? localisation.Get(PhotoManagerText.DuplicatesEmpty) : string.Empty;
                },
                reason => MessageText = localisation.Format(PhotoManagerText.DuplicatesFailed, ("reason", reason)));
        }
        finally
        {
            if (started == generation) loading = false;
        }
    }

    [RelayCommand]
    private async Task KeepAsync(ReviewPhoto photo, CancellationToken cancellationToken)
    {
        if (Sets.FirstOrDefault(set => set.Photos.Contains(photo)) is not { } set) return;

        _ = (await review.SetKeeperAsync(set.Set, photo.Tile.Photo, cancellationToken)).Tap(set.Apply, SaveFailed);
    }

    [RelayCommand]
    private async Task ToggleNotDuplicatesAsync(ReviewSetViewModel set, CancellationToken cancellationToken)
    {
        _ = (await review.MarkNotDuplicatesAsync(set.Set, !set.NotDuplicates, cancellationToken)).Tap(
            marked =>
            {
                set.Apply(marked);
                if (totals is null) return;

                var sign = marked.NotDuplicates ? -1 : 1;
                ShowTotals(totals with
                {
                    Sets = totals.Sets + sign, RedundantPhotos = totals.RedundantPhotos + (sign * (marked.Photos.Count - 1)), WastedBytes = totals.WastedBytes + (sign * marked.WastedBytes)
                });
            },
            SaveFailed);
    }

    /// <summary>Reads the removal list for every kind of set, ignoring the filters so it is complete, and shows its totals; nothing is saved yet.</summary>
    [RelayCommand]
    private async Task PrepareExportAsync(CancellationToken cancellationToken)
    {
        CancelExport();
        _ = (await RemovalList.ReadAsync(review, cancellationToken)).Tap(
            list =>
            {
                (removals, ExportReady) = (list, true);
                ExportText = localisation.Format(PhotoManagerText.DuplicatesExportTotals, ("files", list.Files.ToString("N0", culture)), ("bytes", ByteSize.Format(list.Bytes, culture)));
            },
            reason => ExportText = localisation.Format(PhotoManagerText.DuplicatesExportFailed, ("reason", reason)));
    }

    /// <summary>Asks where to save the removal list read last, then saves it there; closing the dialog saves nothing and keeps the list ready.</summary>
    [RelayCommand]
    private async Task SaveExportAsync(CancellationToken cancellationToken)
    {
        if (removals is not { } list) return;
        if (await saveFilePicker.PickSaveFileAsync(localisation.Get(PhotoManagerText.DuplicatesExportTitle), "duplicate-removal-list.csv", cancellationToken) is not { } path) return;

        _ = (await list.SaveAsync(path, cancellationToken)).Tap(
            _ =>
            {
                CancelExport();
                ExportText = localisation.Format(PhotoManagerText.DuplicatesExportSaved, ("path", path));
            },
            reason => ExportText = localisation.Format(PhotoManagerText.DuplicatesExportSaveFailed, ("reason", reason)));
    }

    /// <summary>Forgets the removal list without saving it.</summary>
    [RelayCommand]
    private void CancelExport() => (removals, ExportReady, ExportText) = (null, false, string.Empty);

    partial void OnSelectedKindChanged(DuplicateKindOption? value) => RefreshCommand.Execute(null);

    partial void OnSelectedAccountChanged(AccountOption? oldValue, AccountOption? newValue)
    {
        if (!showingAccounts && newValue is not null && oldValue?.Id != newValue.Id) RefreshCommand.Execute(null);
    }

    partial void OnFolderFilterChanged(string value) => RefreshCommand.Execute(null);

    partial void OnShowNotDuplicatesChanged(bool value) => RefreshCommand.Execute(null);

    private void SaveFailed(string reason) => MessageText = localisation.Format(PhotoManagerText.DuplicatesSaveFailed, ("reason", reason));

    private void ShowAccounts(IReadOnlyList<AccountOption> accounts)
    {
        var chosen = SelectedAccount?.Id;
        Accounts = [allAccounts, .. accounts];
        var keep = Accounts.FirstOrDefault(option => option.Id == chosen) ?? allAccounts;
        if (ReferenceEquals(SelectedAccount, keep)) return;

        showingAccounts = true;
        SelectedAccount = keep;
        showingAccounts = false;
    }

    private void ShowTotals(ReviewTotals shown)
    {
        totals = shown;
        TotalsText = localisation.Format(
            PhotoManagerText.DuplicatesTotals,
            ("sets", shown.Sets.ToString("N0", culture)), ("photos", shown.RedundantPhotos.ToString("N0", culture)), ("wasted", ByteSize.Format(shown.WastedBytes, culture)));
        NotHashedText = shown.NotHashed == 0 ? string.Empty : localisation.Format(PhotoManagerText.DuplicatesNotHashed, ("count", shown.NotHashed.ToString("N0", culture)));
    }

    private ReviewSetViewModel Describe(ReviewSet set)
    {
        var unknown = localisation.Get(PhotoManagerText.DetailUnknown);
        var photos = set.Photos.Select(photo =>
        {
            var taken = photo.DateTaken?.ToString("G", culture);
            var resolution = photo is { Width: { } width, Height: { } height }
                ? localisation.Format(PhotoManagerText.DetailDimensionsValue, ("width", width.ToString("N0", culture)), ("height", height.ToString("N0", culture)))
                : unknown;
            var date = taken is null ? unknown : photo.DateTakenEstimated == true ? localisation.Format(PhotoManagerText.DetailDateEstimated, ("date", taken)) : taken;

            return new ReviewPhoto(new PhotoTile(photo), resolution, ByteSize.Format(photo.Size, culture), date, photo.LocalPath ?? photo.RelativePath, photo.AccountName);
        }).ToList();

        return new ReviewSetViewModel(set, photos, localisation.Format(PhotoManagerText.DuplicatesWasted, ("wasted", ByteSize.Format(set.WastedBytes, culture))), localisation);
    }
}
