using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Duplicates;

/// <summary>One kind of duplicates the review can show.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Name">The name shown in the picker.</param>
internal sealed record DuplicateKindOption(DuplicateKind Kind, string Name);

/// <summary>One file of a set under review, a photo unless it is an exact copy of another kind, with the details that tell copies apart.</summary>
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
    [NotifyPropertyChangedFor(nameof(CanKeep))]
    public partial bool IsKeeper { get; set; }

    /// <summary>Whether it was on this machine when its page was read.</summary>
    public bool IsOnDisk { get; init; }

    /// <summary>Whether it was moved to the trash from this screen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanKeep))]
    public partial bool IsRemoved { get; set; }

    /// <summary>Whether it can be made the keeper.</summary>
    public bool CanKeep => !IsKeeper && !IsRemoved;

    /// <summary>Whether it can be chosen for removal.</summary>
    [ObservableProperty]
    public partial bool CanChoose { get; private set; }

    /// <summary>Whether the user chose to remove it.</summary>
    [ObservableProperty]
    public partial bool IsChosen { get; set; }

    /// <summary>Why it cannot be chosen; empty when it can, or when the screen shows why in another way.</summary>
    [ObservableProperty]
    public partial string BlockedText { get; private set; } = string.Empty;

    /// <summary>Offers it for removal, or takes the offer and the choice back and says why.</summary>
    /// <param name="offered">Whether it can be chosen.</param>
    /// <param name="blockedText">Why not; empty when there is nothing to say.</param>
    public void Offer(bool offered, string blockedText)
    {
        (CanChoose, BlockedText) = (offered, blockedText);
        IsChosen &= offered;
    }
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
    [NotifyPropertyChangedFor(nameof(HasDuplicates))]
    public partial ReviewSet Set { get; private set; }

    /// <summary>The photos side by side.</summary>
    public IReadOnlyList<ReviewPhoto> Photos { get; }

    /// <summary>The space the set wastes.</summary>
    [ObservableProperty]
    public partial string WastedText { get; set; }

    /// <summary>Whether two copies or more are left, so the set can still be marked not duplicates.</summary>
    public bool HasDuplicates => Set.Photos.Count > 1;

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
/// The removal list export shows how many files and bytes it names before asking where to save it, as CSV or JSON; it never moves or deletes a file.
/// Exact copies can be chosen and, once the user confirms, moved to the trash; never the keeper, a copy another set keeps or one that is not on this machine.
/// </summary>
/// <param name="review">Reads the sets and keeps the decisions.</param>
/// <param name="remover">Moves the chosen copies to the trash.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats dates, numbers and sizes.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
/// <param name="saveFilePicker">Asks where to save the removal list.</param>
/// <param name="pageSize">How many sets one page holds.</param>
internal sealed partial class DuplicateReviewViewModel(
    DuplicateReview review,
    DuplicateRemover remover,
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
    private CancellationTokenSource refresh = new();
    private IReadOnlySet<string>? keptElsewhere;
    private string keptFailure = string.Empty;
    private IReadOnlyList<(ReviewSetViewModel Set, SetRemoval Removal)> pending = [];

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

    /// <summary>How many files are stored only online, so are in no set; empty when none or for the other kinds.</summary>
    [ObservableProperty]
    public partial string OnlineOnlyText { get; private set; } = string.Empty;

    /// <summary>Whether copies can be removed here: exact copies, on a machine with a trash.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RequestRemovalCommand))]
    public partial bool CanRemove { get; private set; }

    /// <summary>Why exact copies cannot be removed at all; empty when they can.</summary>
    [ObservableProperty]
    public partial string RemovalUnavailableText { get; private set; } = string.Empty;

    /// <summary>Whether the user is asked to confirm the removal.</summary>
    [ObservableProperty]
    public partial bool ConfirmingRemoval { get; private set; }

    /// <summary>Whether copies are being compared and moved; the sets cannot be changed meanwhile.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RequestRemovalCommand))]
    public partial bool IsRemoving { get; private set; }

    /// <summary>The question to confirm, that the removal is under way, or how it went; empty otherwise.</summary>
    [ObservableProperty]
    public partial string RemovalText { get; private set; } = string.Empty;

    /// <summary>What became of each file of the last removal.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> RemovalResults { get; private set; } = [];

    private bool CanRequestRemoval => CanRemove && !IsRemoving && Sets.Any(set => set.Photos.Any(photo => photo.IsChosen));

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
    private async Task RefreshAsync()
    {
        // The command takes no token: the toolkit would cancel the earlier run itself, and that run would then throw on the UI thread.
        await refresh.CancelAsync();
        refresh = new CancellationTokenSource();
        var cancellationToken = refresh.Token;
        var started = ++generation;
        ClearRemoval();
        (keptElsewhere, keptFailure, OnlineOnlyText) = (null, string.Empty, string.Empty);
        (loading, HasMore, totals, TotalsText, NotHashedText, MessageText) = (false, true, null, string.Empty, string.Empty, string.Empty);
        foreach (var set in Sets) HideThumbnails(set);
        Sets.Clear();
        RequestRemovalCommand.NotifyCanExecuteChanged();
        var (kind, filter) = (Kind, Filter);
        CanRemove = kind == DuplicateKind.Exact && remover.CanTrash;
        RemovalUnavailableText = kind == DuplicateKind.Exact && !CanRemove ? localisation.Get(PhotoManagerText.DuplicatesNoTrash) : string.Empty;
        try
        {
            // SQLite blocks the thread it runs on, so no read runs on the UI thread.
            var accounts = await Task.Run(() => review.AccountsAsync(cancellationToken), cancellationToken);
            var read = await Task.Run(() => review.TotalsAsync(kind, filter, cancellationToken), cancellationToken);
            if (started != generation) return;

            _ = accounts.Tap(ShowAccounts);
            _ = read.Tap(ShowTotals, reason => MessageText = localisation.Format(PhotoManagerText.DuplicatesFailed, ("reason", reason)));
            await LoadMoreAsync();
            if (started != generation || !CanRemove) return;

            var kept = await Task.Run(() => review.KeptPathsAsync(cancellationToken), cancellationToken);
            if (started != generation) return;

            _ = kept.Tap(paths => keptElsewhere = paths, reason => RemovalUnavailableText = keptFailure = localisation.Format(PhotoManagerText.DuplicatesKeptFailed, ("reason", reason)));
            foreach (var set in Sets) OfferCopies(set);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A newer refresh took over.
        }
    }

    [RelayCommand]
    private async Task LoadMoreAsync()
    {
        if (loading || !HasMore) return;

        loading = true;
        var started = generation;
        var cancellationToken = refresh.Token;
        var (kind, filter, after) = (Kind, Filter, Sets.Count == 0 ? null : Sets[^1].Set);
        try
        {
            var (page, onDisk) = await Task.Run(async () =>
            {
                var read = await review.PageAsync(kind, filter, after, pageSize, cancellationToken);

                return (read, OnDisk(read));
            }, cancellationToken);
            if (started != generation) return;

            _ = page.Tap(
                sets =>
                {
                    foreach (var set in sets) Sets.Add(Describe(set, onDisk));
                    HasMore = sets.Count == pageSize;
                    MessageText = Sets.Count == 0 ? localisation.Get(PhotoManagerText.DuplicatesEmpty) : string.Empty;
                },
                reason => MessageText = localisation.Format(PhotoManagerText.DuplicatesFailed, ("reason", reason)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // A newer refresh took over.
        }
        finally
        {
            if (started == generation) loading = false;
        }
    }

    [RelayCommand]
    private async Task KeepAsync(ReviewPhoto photo, CancellationToken cancellationToken)
    {
        if (IsRemoving || photo.IsRemoved || Sets.FirstOrDefault(set => set.Photos.Contains(photo)) is not { } set) return;

        ClearRemoval();
        _ = (await review.SetKeeperAsync(set.Set, photo.Tile.Photo, cancellationToken)).Tap(changed => Apply(set, changed), SaveFailed);
    }

    [RelayCommand]
    private async Task ToggleNotDuplicatesAsync(ReviewSetViewModel set, CancellationToken cancellationToken)
    {
        if (IsRemoving) return;

        ClearRemoval();
        _ = (await review.MarkNotDuplicatesAsync(set.Set, !set.NotDuplicates, cancellationToken)).Tap(
            marked =>
            {
                Apply(set, marked);
                if (totals is null) return;

                var sign = marked.NotDuplicates ? -1 : 1;
                ShowTotals(totals with
                {
                    Sets = totals.Sets + sign, RedundantPhotos = totals.RedundantPhotos + (sign * (marked.Photos.Count - 1)), WastedBytes = totals.WastedBytes + (sign * marked.WastedBytes)
                });
            },
            SaveFailed);
    }

    /// <summary>Asks the user to confirm removing the chosen copies, saying how many and their size; nothing is moved yet.</summary>
    [RelayCommand(CanExecute = nameof(CanRequestRemoval))]
    private void RequestRemoval()
    {
        ClearRemoval();
        pending =
        [
            .. Sets.Select(set => (Set: set, Chosen: set.Photos.Where(photo => photo.IsChosen).ToList())).Where(set => set.Chosen.Count > 0)
                .Select(set => (set.Set, new SetRemoval(set.Set.Set.Keeper.LocalPath!, [.. set.Chosen.Select(photo => photo.Path)])))
        ];
        if (pending.Count == 0) return;

        ConfirmingRemoval = true;
        RemovalText = localisation.Format(PhotoManagerText.DuplicatesRemoveConfirm,
            ("files", pending.Sum(set => set.Removal.Copies.Count).ToString("N0", culture)),
            ("bytes", ByteSize.Format(pending.Sum(set => set.Removal.Copies.Count * set.Set.Set.Keeper.Size), culture)));
    }

    /// <summary>Moves the copies the user confirmed to the trash and shows what became of each. The sets stay in view, their removed copies marked, until the next refresh.</summary>
    [RelayCommand]
    private async Task ConfirmRemovalAsync()
    {
        if (pending.Count == 0 || IsRemoving) return;

        var (confirmed, started) = (pending, generation);
        ClearRemoval();
        (IsRemoving, RemovalText) = (true, localisation.Get(PhotoManagerText.DuplicatesRemoving));
        try
        {
            var results = await Task.Run(() => remover.RemoveAsync([.. confirmed.Select(set => set.Removal)], CancellationToken.None));
            var removed = results.Where(result => result.Outcome == RemovalOutcome.Removed).Select(result => result.Path).ToHashSet(StringComparer.Ordinal);
            foreach (var (set, _) in confirmed) TakeOut(set, removed, started == generation);
            RemovalText = localisation.Format(PhotoManagerText.DuplicatesRemoved, ("moved", removed.Count.ToString("N0", culture)), ("left", (results.Count - removed.Count).ToString("N0", culture)));
            // Those left in place first: they are what the user may have to act on.
            RemovalResults = [.. results.OrderBy(result => result.Outcome == RemovalOutcome.Removed).Select(result => localisation.Format(ResultText(result.Outcome), ("path", result.Path), ("detail", result.Detail)))];
        }
        finally
        {
            IsRemoving = false;
        }
    }

    /// <summary>Drops the question without moving anything; the choices stay.</summary>
    [RelayCommand]
    private void CancelRemoval() => ClearRemoval();

    /// <summary>Reads the removal list for every kind of set, ignoring the filters so it is complete, and shows its totals; nothing is saved yet.</summary>
    [RelayCommand]
    private async Task PrepareExportAsync(CancellationToken cancellationToken)
    {
        CancelExport();
        _ = (await Task.Run(() => RemovalList.ReadAsync(review, cancellationToken), cancellationToken)).Tap(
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

    private static LocalisationKey ResultText(RemovalOutcome outcome) => outcome switch
    {
        RemovalOutcome.Removed => PhotoManagerText.DuplicatesResultRemoved,
        RemovalOutcome.Changed => PhotoManagerText.DuplicatesResultChanged,
        RemovalOutcome.Missing => PhotoManagerText.DuplicatesResultMissing,
        RemovalOutcome.Link => PhotoManagerText.DuplicatesResultLink,
        _ => PhotoManagerText.DuplicatesResultFailed
    };

    private static HashSet<string> OnDisk(Result<IReadOnlyList<ReviewSet>, string> page)
        => page.Match(sets => sets.SelectMany(set => set.Photos).Select(photo => photo.LocalPath).OfType<string>().Where(File.Exists).ToHashSet(StringComparer.Ordinal), _ => []);

    // While files are being moved the text says so, and stays.
    private void ClearRemoval()
    {
        (pending, ConfirmingRemoval, RemovalResults) = ([], false, []);
        if (!IsRemoving) RemovalText = string.Empty;
    }

    private void Apply(ReviewSetViewModel set, ReviewSet changed)
    {
        set.Apply(changed);
        OfferCopies(set);
    }

    private void OfferCopies(ReviewSetViewModel set)
    {
        var keeperOnDisk = set.Photos.Any(photo => photo.IsKeeper && photo.IsOnDisk);
        foreach (var photo in set.Photos)
        {
            LocalisationKey? blocked = photo.IsRemoved ? PhotoManagerText.DuplicatesBlockedTrashed
                : !CanRemove || photo.IsKeeper || set.NotDuplicates || keptFailure.Length > 0 ? null
                : !photo.IsOnDisk ? PhotoManagerText.DuplicatesBlockedNotHere
                : !keeperOnDisk ? PhotoManagerText.DuplicatesBlockedKeeperNotHere
                : keptElsewhere is null ? PhotoManagerText.DuplicatesBlockedChecking
                : keptElsewhere.Contains(photo.Path) ? PhotoManagerText.DuplicatesBlockedKept
                : null;
            var offered = blocked is null && CanRemove && !photo.IsKeeper && !set.NotDuplicates && keptElsewhere is not null;
            photo.Offer(offered, blocked is { } why ? localisation.Get(why) : string.Empty);
        }
    }

    // shortcut: a refresh counts trashed copies again until CloudSync reports them gone; leave out files missing from disk if that takes long enough to confuse.
    // Marks the set's removed copies and leaves them out of its figures and, unless a refresh read the totals again meanwhile, out of the totals.
    private void TakeOut(ReviewSetViewModel set, HashSet<string> removed, bool countTotals)
    {
        var gone = set.Photos.Where(photo => !photo.IsRemoved && removed.Contains(photo.Path)).ToList();
        if (gone.Count == 0) return;

        foreach (var photo in gone) photo.IsRemoved = true;
        var before = set.Set;
        var freed = gone.Count * before.Keeper.Size;
        Apply(set, before with { Photos = [.. before.Photos.Where(photo => !removed.Contains(photo.LocalPath!))], WastedBytes = before.WastedBytes - freed });
        set.WastedText = Wasted(set.Set.WastedBytes);
        if (countTotals && totals is not null)
        {
            ShowTotals(totals with { Sets = totals.Sets - (set.HasDuplicates ? 0 : 1), RedundantPhotos = totals.RedundantPhotos - gone.Count, WastedBytes = totals.WastedBytes - freed });
        }
    }

    // Any change to the choices withdraws the question: it named other files.
    private void ChoiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ReviewPhoto.IsChosen)) return;

        ClearRemoval();
        RequestRemovalCommand.NotifyCanExecuteChanged();
    }

    private string Wasted(long bytes) => localisation.Format(PhotoManagerText.DuplicatesWasted, ("wasted", ByteSize.Format(bytes, culture)));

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
        OnlineOnlyText = shown.OnlineOnly == 0 ? string.Empty : localisation.Format(PhotoManagerText.DuplicatesOnlineOnly, ("count", shown.OnlineOnly.ToString("N0", culture)));
    }

    private ReviewSetViewModel Describe(ReviewSet set, HashSet<string> onDisk)
    {
        var unknown = localisation.Get(PhotoManagerText.DetailUnknown);
        var photos = set.Photos.Select(photo =>
        {
            var taken = photo.DateTaken?.ToString("G", culture);
            var resolution = photo is { Width: { } width, Height: { } height }
                ? localisation.Format(PhotoManagerText.DetailDimensionsValue, ("width", width.ToString("N0", culture)), ("height", height.ToString("N0", culture)))
                : unknown;
            var date = taken is null ? unknown : photo.DateTakenEstimated == true ? localisation.Format(PhotoManagerText.DetailDateEstimated, ("date", taken)) : taken;

            var path = photo.LocalPath ?? photo.RelativePath;
            var shown = new ReviewPhoto(new PhotoTile(photo) { OtherType = OtherType(photo) }, resolution, ByteSize.Format(photo.Size, culture), date, path, photo.AccountName) { IsOnDisk = onDisk.Contains(path) };
            shown.PropertyChanged += ChoiceChanged;

            return shown;
        }).ToList();
        var described = new ReviewSetViewModel(set, photos, Wasted(set.WastedBytes), localisation);
        OfferCopies(described);

        return described;
    }

    private string? OtherType(Photo photo)
    {
        if (photo.Kind != FileKind.Other) return null;

        var extension = Path.GetExtension(photo.RelativePath).TrimStart('.');

        return extension.Length == 0 ? localisation.Get(PhotoManagerText.NoExtension) : extension.ToUpper(culture);
    }
}
