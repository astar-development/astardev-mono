using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Photos;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Cleanup;

/// <summary>A clean-up tab to choose from.</summary>
/// <param name="Kind">The kind of clutter.</param>
/// <param name="Name">Its name, in the user's language.</param>
internal sealed record CleanupKindOption(CleanupKind Kind, string Name);

/// <summary>One file of clutter as the clean-up screen shows it.</summary>
/// <param name="item">The file and why it is clutter.</param>
/// <param name="details">Its size, and its resolution and length when known, ready to show.</param>
/// <param name="reason">Why it is clutter, ready to show.</param>
internal sealed partial class CleanupItemViewModel(CleanupItem item, string details, string reason) : ObservableObject
{
    /// <summary>The file's thumbnail and name.</summary>
    public PhotoTile Tile { get; } = new(item.Photo);

    /// <summary>The file's id.</summary>
    public Guid ItemId => item.Photo.ItemId;

    /// <summary>The file's size in bytes.</summary>
    public long Size => item.Photo.Size;

    /// <summary>Its size, and its resolution and length when known.</summary>
    public string Details { get; } = details;

    /// <summary>Why it is clutter.</summary>
    public string Reason { get; } = reason;

    /// <summary>Where it is.</summary>
    public string Path { get; } = item.Photo.LocalPath ?? item.Photo.RelativePath;

    /// <summary>Whether the user ticked it.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Whether it is on the removal list.</summary>
    [ObservableProperty]
    public partial bool Listed { get; set; } = item.Listed;
}

/// <summary>
/// The clean-up review: screenshots, blurry or badly exposed shots and large videos, one tab each, largest first.
/// The user ticks files and keeps them (not clutter, remembered) or puts them on the removal list, then exports the list as CSV or JSON. Nothing is deleted.
/// </summary>
/// <param name="review">Reads the clutter and keeps the decisions.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats numbers and sizes.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
/// <param name="saveFilePicker">Asks where to save the removal list.</param>
/// <param name="pageSize">How many files one page holds.</param>
internal sealed partial class CleanupReviewViewModel(
    CleanupReview review,
    ThumbnailCache thumbnails,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post,
    ISaveFilePicker saveFilePicker,
    int pageSize = CleanupReviewViewModel.DefaultPageSize) : ObservableObject
{
    /// <summary>How many files one page holds unless told otherwise.</summary>
    public const int DefaultPageSize = 60;

    private const double Mega = 1_000_000;

    private bool loading;
    private int generation;
    private CleanupTotals? totals;
    private RemovalList? removals;

    /// <summary>The tabs to choose from.</summary>
    public IReadOnlyList<CleanupKindOption> Kinds { get; } =
    [
        new(CleanupKind.Screenshots, localisation.Get(PhotoManagerText.CleanupScreenshots)),
        new(CleanupKind.Blurry, localisation.Get(PhotoManagerText.CleanupBlurry)),
        new(CleanupKind.LargeVideos, localisation.Get(PhotoManagerText.CleanupLargeVideos))
    ];

    /// <summary>The tab shown; screenshots until the user picks another.</summary>
    [ObservableProperty]
    public partial CleanupKindOption? SelectedKind { get; set; }

    /// <summary>A photo less sharp than this is blurry.</summary>
    [ObservableProperty]
    public partial double SharpnessBelow { get; set; } = CleanupThresholds.Default.SharpnessBelow;

    /// <summary>A photo with at least this percentage of nearly black, or nearly white, pixels is badly exposed.</summary>
    [ObservableProperty]
    public partial double ExposurePercent { get; set; } = CleanupThresholds.Default.ExposureShare * 100;

    /// <summary>A video at least this many megabytes is large.</summary>
    [ObservableProperty]
    public partial double VideoMegabytes { get; set; } = CleanupThresholds.Default.VideoBytes / Mega;

    /// <summary>A video with at least this many megabytes per minute is large for its length.</summary>
    [ObservableProperty]
    public partial double VideoMegabytesPerMinute { get; set; } = CleanupThresholds.Default.VideoBytesPerMinute / Mega;

    /// <summary>The files loaded so far, largest first.</summary>
    public ObservableCollection<CleanupItemViewModel> Items { get; } = [];

    /// <summary>Whether there may be files beyond those loaded.</summary>
    [ObservableProperty]
    public partial bool HasMore { get; private set; } = true;

    /// <summary>How many files the tab lists and the space they take.</summary>
    [ObservableProperty]
    public partial string TotalsText { get; private set; } = string.Empty;

    /// <summary>That the tab is empty, or why it could not be loaded or a decision saved; empty otherwise.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    /// <summary>Whether the removal list is read and waits for the user to save or cancel it.</summary>
    [ObservableProperty]
    public partial bool ExportReady { get; private set; }

    /// <summary>How many files and bytes the removal list names, where it was saved, or why it could not be read or saved; empty otherwise.</summary>
    [ObservableProperty]
    public partial string ExportText { get; private set; } = string.Empty;

    private CleanupKind Kind => SelectedKind?.Kind ?? CleanupKind.Screenshots;

    private CleanupThresholds Thresholds
        => new(SharpnessBelow, (float)(ExposurePercent / 100), (long)(VideoMegabytes * Mega), (long)(VideoMegabytesPerMinute * Mega));

    private IReadOnlyList<CleanupItemViewModel> Selected => [.. Items.Where(item => item.IsSelected)];

    /// <summary>Loads the thumbnail of a file that came into view.</summary>
    /// <param name="item">The file now in view.</param>
    public void ShowThumbnail(CleanupItemViewModel item) => _ = item.Tile.ShowThumbnailAsync(thumbnails, images, post);

    /// <summary>Stops loading the thumbnail of a file that scrolled out of view and lets go of it.</summary>
    /// <param name="item">The file no longer in view.</param>
    public static void HideThumbnail(CleanupItemViewModel item) => item.Tile.Release();

    /// <summary>Reads the totals and the first page again for the chosen tab and thresholds; an answer that arrives after a newer refresh started is dropped.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var started = ++generation;
        (loading, HasMore, totals, TotalsText, MessageText) = (false, true, null, string.Empty, string.Empty);
        foreach (var item in Items) HideThumbnail(item);
        Items.Clear();
        var read = await review.TotalsAsync(Kind, Thresholds, cancellationToken);
        if (started != generation) return;

        _ = read.Tap(ShowTotals, Failed);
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
            var (kind, thresholds) = (Kind, Thresholds);
            var page = await review.PageAsync(kind, thresholds, Items.Count, pageSize, cancellationToken);
            if (started != generation) return;

            _ = page.Tap(
                items =>
                {
                    foreach (var item in items) Items.Add(Describe(item));
                    HasMore = items.Count == pageSize;
                    MessageText = Items.Count == 0 ? localisation.Get(PhotoManagerText.CleanupEmpty) : string.Empty;
                },
                Failed);
        }
        finally
        {
            if (started == generation) loading = false;
        }
    }

    /// <summary>Ticks every loaded file, or clears every tick when all are ticked.</summary>
    [RelayCommand]
    private void SelectAll()
    {
        var tick = Items.Any(item => !item.IsSelected);
        foreach (var item in Items) item.IsSelected = tick;
    }

    /// <summary>Keeps the ticked files: they are not clutter, leave every tab and the removal list, and stay out after a refresh.</summary>
    [RelayCommand]
    private async Task KeepSelectedAsync(CancellationToken cancellationToken)
    {
        var selected = Selected;
        if (selected.Count == 0) return;

        _ = (await review.KeepAsync([.. selected.Select(item => item.ItemId)], cancellationToken)).Tap(
            kept =>
            {
                foreach (var item in selected)
                {
                    HideThumbnail(item);
                    _ = Items.Remove(item);
                }

                if (totals is not null) ShowTotals(new CleanupTotals(totals.Files - selected.Count, totals.Bytes - selected.Sum(item => item.Size)));
            },
            SaveFailed);
    }

    /// <summary>Puts the ticked files on the removal list.</summary>
    [RelayCommand]
    private Task ListSelectedAsync(CancellationToken cancellationToken) => SetListedAsync(true, cancellationToken);

    /// <summary>Takes the ticked files off the removal list.</summary>
    [RelayCommand]
    private Task UnlistSelectedAsync(CancellationToken cancellationToken) => SetListedAsync(false, cancellationToken);

    /// <summary>Reads the removal list, every listed file on every tab, and shows its totals; nothing is saved yet.</summary>
    [RelayCommand]
    private async Task PrepareExportAsync(CancellationToken cancellationToken)
    {
        CancelExport();
        _ = (await review.RemovalListAsync(Thresholds, cancellationToken)).Tap(
            list =>
            {
                (removals, ExportReady) = (list, true);
                ExportText = localisation.Format(PhotoManagerText.CleanupExportTotals, ("files", list.Files.ToString("N0", culture)), ("bytes", ByteSize.Format(list.Bytes, culture)));
            },
            reason => ExportText = localisation.Format(PhotoManagerText.DuplicatesExportFailed, ("reason", reason)));
    }

    /// <summary>Asks where to save the removal list read last, then saves it there; closing the dialog saves nothing and keeps the list ready.</summary>
    [RelayCommand]
    private async Task SaveExportAsync(CancellationToken cancellationToken)
    {
        if (removals is not { } list) return;
        if (await saveFilePicker.PickSaveFileAsync(localisation.Get(PhotoManagerText.CleanupExportTitle), "clean-up-removal-list.csv", cancellationToken) is not { } path) return;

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

    partial void OnSelectedKindChanged(CleanupKindOption? value) => RefreshCommand.Execute(null);

    partial void OnSharpnessBelowChanged(double value) => RefreshCommand.Execute(null);

    partial void OnExposurePercentChanged(double value) => RefreshCommand.Execute(null);

    partial void OnVideoMegabytesChanged(double value) => RefreshCommand.Execute(null);

    partial void OnVideoMegabytesPerMinuteChanged(double value) => RefreshCommand.Execute(null);

    private async Task SetListedAsync(bool listed, CancellationToken cancellationToken)
    {
        var selected = Selected;
        if (selected.Count == 0) return;

        _ = (await review.ListAsync([.. selected.Select(item => item.ItemId)], listed, cancellationToken)).Tap(
            _ =>
            {
                foreach (var item in selected) (item.Listed, item.IsSelected) = (listed, false);
            },
            SaveFailed);
    }

    private void Failed(string reason) => MessageText = localisation.Format(PhotoManagerText.CleanupFailed, ("reason", reason));

    private void SaveFailed(string reason) => MessageText = localisation.Format(PhotoManagerText.CleanupSaveFailed, ("reason", reason));

    private void ShowTotals(CleanupTotals shown)
    {
        totals = shown;
        TotalsText = localisation.Format(PhotoManagerText.CleanupTotals, ("files", shown.Files.ToString("N0", culture)), ("bytes", ByteSize.Format(shown.Bytes, culture)));
    }

    private CleanupItemViewModel Describe(CleanupItem item)
    {
        var photo = item.Photo;
        List<string> details = [ByteSize.Format(photo.Size, culture)];
        if (photo is { Width: { } width, Height: { } height })
        {
            details.Add(localisation.Format(PhotoManagerText.DetailDimensionsValue, ("width", width.ToString("N0", culture)), ("height", height.ToString("N0", culture))));
        }

        if (photo.DurationSeconds is { } seconds) details.Add(TimeSpan.FromSeconds(Math.Round(seconds)).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss", culture));

        return new CleanupItemViewModel(item, string.Join(" · ", details), localisation.Get(ReasonText(item.Reason)));
    }

    private static LocalisationKey ReasonText(CleanupReason reason) => reason switch
    {
        CleanupReason.ScreenshotName => PhotoManagerText.CleanupReasonScreenshotName,
        CleanupReason.ScreenshotFolder => PhotoManagerText.CleanupReasonScreenshotFolder,
        CleanupReason.ScreenshotSize => PhotoManagerText.CleanupReasonScreenshotSize,
        CleanupReason.ScreenshotTag => PhotoManagerText.CleanupReasonScreenshotTag,
        CleanupReason.Blurry => PhotoManagerText.CleanupReasonBlurry,
        CleanupReason.TooDark => PhotoManagerText.CleanupReasonTooDark,
        CleanupReason.TooBright => PhotoManagerText.CleanupReasonTooBright,
        CleanupReason.LargeVideo => PhotoManagerText.CleanupReasonLargeVideo,
        _ => PhotoManagerText.CleanupReasonHighBitrateVideo
    };
}
