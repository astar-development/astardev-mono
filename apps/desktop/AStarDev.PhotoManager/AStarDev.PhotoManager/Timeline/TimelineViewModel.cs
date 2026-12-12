using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Photos;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoManager.Timeline;

/// <summary>The photos taken on one day, under a header such as "Saturday 14 June 2019, 42 photos".</summary>
/// <param name="Date">The day.</param>
/// <param name="Header">The day and how many photos were taken on it, counted in full however many are loaded.</param>
internal sealed record TimelineDay(DateOnly Date, string Header)
{
    /// <summary>The day's photos loaded so far, newest first.</summary>
    public ObservableCollection<PhotoTile> Photos { get; } = [];
}

/// <summary>One year or month when zoomed out: its newest photo as cover, its name and how many photos it holds.</summary>
/// <param name="Bucket">The year or month.</param>
/// <param name="Label">Its name, such as "2019" or "June 2019".</param>
/// <param name="CountText">How many photos, such as "42 photos".</param>
/// <param name="Cover">Its newest photo.</param>
internal sealed record TimelineBucketTile(TimelineBucket Bucket, string Label, string CountText, PhotoTile Cover);

/// <summary>One year or month on the scrubber down the side of the timeline.</summary>
/// <param name="Start">The first day of the year or month.</param>
/// <param name="Label">The year, or the month's short name.</param>
/// <param name="IsYear">Whether this is a year rather than a month.</param>
internal sealed record ScrubberEntry(DateOnly Start, string Label, bool IsYear);

/// <summary>
/// The timeline: the photo index by when each photo was taken (see <see cref="PhotoTimeline"/>), zooming from years to months to days.
/// At day level the photos page in newest first under day headers; a jump, the scrubber or a month starts the list at a date. Zoomed out, each year or month shows its newest photo.
/// The viewer steps through the photos in timeline order, loading the next page when it reaches the end. Photos with only a fallback date are not on the timeline.
/// </summary>
/// <param name="timeline">Counts and pages the photo index by date.</param>
/// <param name="database">The photo index, for the accounts and the cover photos.</param>
/// <param name="marks">Stores the favourites and the photos never to be shown.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="folders">Opens the folder that holds a photo.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats dates and numbers.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
/// <param name="pageSize">How many photos one page holds.</param>
internal sealed partial class TimelineViewModel(
    PhotoTimeline timeline,
    PhotoDatabase database,
    PhotoMarkStore marks,
    ThumbnailCache thumbnails,
    IFolderOpener folders,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post,
    int pageSize = TimelineViewModel.DefaultPageSize) : PhotoListViewModel(marks, thumbnails, folders, localisation, culture, images, post)
{
    /// <summary>How many photos one page holds unless told otherwise.</summary>
    public const int DefaultPageSize = 200;

    private readonly List<PhotoTile> ordered = [];
    private Dictionary<DateOnly, int> dayCounts = [];
    private TimelineFilter filter = new();
    private DateTime? before;
    private bool loading;
    private int generation;

    /// <summary>"All accounts", then each account in the photo index by name.</summary>
    public ObservableCollection<AccountOption> Accounts { get; } = [];

    /// <summary>The account whose photos to show; <see cref="RefreshCommand"/> applies a change.</summary>
    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    /// <summary>Whether only starred photos show; <see cref="RefreshCommand"/> applies a change.</summary>
    [ObservableProperty]
    public partial bool FavouritesOnly { get; set; }

    /// <summary>Whether photos marked never to be shown are left out; <see cref="RefreshCommand"/> applies a change.</summary>
    [ObservableProperty]
    public partial bool HideNeverShown { get; set; }

    /// <summary>How finely the timeline groups the photos.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDayLevel), nameof(IsYearLevel), nameof(IsMonthLevel))]
    public partial TimelineLevel Level { get; private set; } = TimelineLevel.Day;

    /// <summary>Whether the photos show under day headers rather than as years or months.</summary>
    public bool IsDayLevel => Level == TimelineLevel.Day;

    /// <summary>Whether the timeline shows years.</summary>
    public bool IsYearLevel => Level == TimelineLevel.Year;

    /// <summary>Whether the timeline shows months.</summary>
    public bool IsMonthLevel => Level == TimelineLevel.Month;

    /// <summary>The days loaded so far, newest first.</summary>
    public ObservableCollection<TimelineDay> Days { get; } = [];

    /// <summary>The years or months when zoomed out, newest first.</summary>
    public ObservableCollection<TimelineBucketTile> Buckets { get; } = [];

    /// <summary>Every year, each followed by its months, newest first.</summary>
    public ObservableCollection<ScrubberEntry> Scrubber { get; } = [];

    /// <summary>The date <see cref="JumpCommand"/> goes to.</summary>
    [ObservableProperty]
    public partial DateTime? JumpDate { get; set; }

    /// <summary>The year or month the view brings into view after zooming in to months; <see langword="null"/> for none.</summary>
    [ObservableProperty]
    public partial TimelineBucketTile? ScrollTarget { get; private set; }

    /// <summary>Whether the timeline may hold photos beyond those loaded.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    public partial bool HasMore { get; private set; } = true;

    /// <inheritdoc/>
    protected override IList<PhotoTile> ViewerPhotos => ordered;

    /// <inheritdoc/>
    protected override bool HasMorePhotos => HasMore;

    /// <inheritdoc/>
    protected override Task LoadMorePhotosAsync(CancellationToken cancellationToken) => LoadMoreAsync(cancellationToken);

    /// <summary>Reads the accounts once, then the timeline.</summary>
    [RelayCommand]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        if (Accounts.Count == 0)
        {
            var read = await database.ReadAsync(
                async (context, token) => (await context.Photos.Select(photo => new { photo.AccountId, photo.AccountName }).Distinct().ToListAsync(token))
                    .ConvertAll(account => new AccountOption(account.AccountId, account.AccountName)),
                cancellationToken);
            if (read is not Ok<List<AccountOption>, string> { Value: var accounts })
            {
                Failed(Reason(read));
                return;
            }

            Accounts.Add(new AccountOption(null, Localisation.Get(PhotoManagerText.AllAccounts)));
            foreach (var account in accounts.OrderBy(account => account.Name, StringComparer.CurrentCultureIgnoreCase)) Accounts.Add(account);
            SelectedAccount = Accounts[0];
        }

        await RefreshAsync(cancellationToken);
    }

    /// <summary>Applies the filters: reads the day counts and the scrubber again, and starts the days from the newest photo.</summary>
    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        filter = new TimelineFilter(SelectedAccount?.Id, FavouritesOnly, HideNeverShown);
        var days = await timeline.BucketsAsync(TimelineLevel.Day, filter, cancellationToken);
        var months = await timeline.BucketsAsync(TimelineLevel.Month, filter, cancellationToken);
        if (days is not Ok<IReadOnlyList<TimelineBucket>, string> { Value: var dayBuckets } || months is not Ok<IReadOnlyList<TimelineBucket>, string> { Value: var monthBuckets })
        {
            Failed(Reason(days) + Reason(months));
            return;
        }

        dayCounts = dayBuckets.ToDictionary(bucket => bucket.Start, bucket => bucket.Count);
        ShowScrubber(monthBuckets);
        if (Level == TimelineLevel.Day) await StartDaysAsync(null, cancellationToken);
        else await ShowLevelAsync(Level, cancellationToken);
    }

    /// <summary>Zooms to years, months or days.</summary>
    /// <param name="level">How finely to group the photos.</param>
    [RelayCommand]
    private async Task ShowLevelAsync(TimelineLevel level, CancellationToken cancellationToken)
    {
        Level = level;
        ScrollTarget = null;
        if (level == TimelineLevel.Day)
        {
            if (Days.Count == 0) await StartDaysAsync(before, cancellationToken);
            return;
        }

        foreach (var bucket in Buckets) bucket.Cover.Release();
        Buckets.Clear();
        var read = await timeline.BucketsAsync(level, filter, cancellationToken);
        if (read is not Ok<IReadOnlyList<TimelineBucket>, string> { Value: var buckets })
        {
            Failed(Reason(read));
            return;
        }

        var ids = buckets.Select(bucket => bucket.CoverItemId).ToList();
        var covers = await database.ReadAsync(async (context, token) => (
            Photos: await context.Photos.AsNoTracking().Where(photo => ids.Contains(photo.ItemId)).ToDictionaryAsync(photo => photo.ItemId, token),
            Marks: await context.PhotoMarks.AsNoTracking().Where(mark => ids.Contains(mark.ItemId)).ToDictionaryAsync(mark => mark.ItemId, token)), cancellationToken);
        if (covers is not Ok<(Dictionary<Guid, Photo> Photos, Dictionary<Guid, PhotoMark> Marks), string> { Value: var found })
        {
            Failed(Reason(covers));
            return;
        }

        foreach (var bucket in buckets.Where(bucket => found.Photos.ContainsKey(bucket.CoverItemId)))
        {
            var label = level == TimelineLevel.Year ? bucket.Start.Year.ToString(Culture) : bucket.Start.ToString(Localisation.Get(PhotoManagerText.TimelineMonthFormat), Culture);
            Buckets.Add(new TimelineBucketTile(bucket, label, CountText(bucket.Count), new PhotoTile(found.Photos[bucket.CoverItemId], found.Marks.GetValueOrDefault(bucket.CoverItemId))));
        }

        MessageText = Buckets.Count == 0 ? Localisation.Get(PhotoManagerText.TimelineEmpty) : string.Empty;
    }

    /// <summary>Zooms in: a year to its months, bringing its newest month into view; a month to its days, starting the list at the month's end.</summary>
    /// <param name="tile">The year or month picked.</param>
    [RelayCommand]
    private async Task OpenBucketAsync(TimelineBucketTile tile, CancellationToken cancellationToken)
    {
        if (Level == TimelineLevel.Year)
        {
            await ShowLevelAsync(TimelineLevel.Month, cancellationToken);
            ScrollTarget = Buckets.FirstOrDefault(month => month.Bucket.Start.Year == tile.Bucket.Start.Year);
            return;
        }

        await StartDaysAsync(tile.Bucket.Start.AddMonths(1).ToDateTime(TimeOnly.MinValue), cancellationToken);
    }

    /// <summary>Shows the days from the end of <see cref="JumpDate"/> back.</summary>
    [RelayCommand]
    private Task JumpAsync(CancellationToken cancellationToken)
        => JumpDate is { } date ? StartDaysAsync(date.Date.AddDays(1), cancellationToken) : Task.CompletedTask;

    /// <summary>Shows the days from the end of a year or month on the scrubber back.</summary>
    /// <param name="entry">The year or month picked.</param>
    [RelayCommand]
    private Task ScrubAsync(ScrubberEntry entry, CancellationToken cancellationToken)
        => StartDaysAsync((entry.IsYear ? entry.Start.AddYears(1) : entry.Start.AddMonths(1)).ToDateTime(TimeOnly.MinValue), cancellationToken);

    [RelayCommand]
    private async Task LoadMoreAsync(CancellationToken cancellationToken)
    {
        if (loading || !HasMore) return;

        loading = true;
        var started = generation;
        try
        {
            var after = ordered.Count == 0 ? null : TimelineCursor.After(ordered[^1].Photo);
            var page = await timeline.PageAsync(new TimelineRange(Before: before), after, pageSize, filter, cancellationToken);
            if (started != generation) return;

            _ = page.Tap(photos =>
            {
                foreach (var found in photos) Add(new PhotoTile(found.Photo, found.Mark));
                HasMore = photos.Count == pageSize;
                MessageText = ordered.Count == 0 ? Localisation.Get(PhotoManagerText.TimelineEmpty) : string.Empty;
            }, Failed);
            NextCommand.NotifyCanExecuteChanged();
        }
        finally
        {
            if (started == generation) loading = false;
        }
    }

    // shortcut: a jump lists from the chosen date back only; scrolling up does not load newer photos again. Use the scrubber or Refresh to go newer.
    private async Task StartDaysAsync(DateTime? from, CancellationToken cancellationToken)
    {
        generation++;
        (loading, HasMore, SelectedPhoto, before, Level, ScrollTarget) = (false, true, null, from, TimelineLevel.Day, null);
        Close();
        foreach (var tile in ordered) tile.Release();
        ordered.Clear();
        Days.Clear();
        await LoadMoreAsync(cancellationToken);
    }

    private void Add(PhotoTile tile)
    {
        var date = DateOnly.FromDateTime(tile.Photo.TimelineDate!.Value);
        if (Days.Count == 0 || Days[^1].Date != date)
        {
            var count = dayCounts.GetValueOrDefault(date);
            var day = date.ToString(Localisation.Get(PhotoManagerText.TimelineDayFormat), Culture);
            Days.Add(new TimelineDay(date, count == 1
                ? Localisation.Format(PhotoManagerText.TimelineHeaderOne, ("date", day))
                : Localisation.Format(PhotoManagerText.TimelineHeader, ("date", day), ("count", count.ToString("N0", Culture)))));
        }

        Days[^1].Photos.Add(tile);
        ordered.Add(tile);
    }

    private void ShowScrubber(IReadOnlyList<TimelineBucket> months)
    {
        Scrubber.Clear();
        var monthFormat = Localisation.Get(PhotoManagerText.TimelineScrubberMonthFormat);
        foreach (var year in months.GroupBy(month => month.Start.Year))
        {
            Scrubber.Add(new ScrubberEntry(new DateOnly(year.Key, 1, 1), year.Key.ToString(Culture), IsYear: true));
            foreach (var month in year) Scrubber.Add(new ScrubberEntry(month.Start, month.Start.ToString(monthFormat, Culture), IsYear: false));
        }
    }

    private string CountText(int count)
        => count == 1 ? Localisation.Get(PhotoManagerText.TimelineCountOne) : Localisation.Format(PhotoManagerText.TimelineCount, ("count", count.ToString("N0", Culture)));

    private static string Reason<T>(Result<T, string> result) => result is Fail<T, string> failed ? failed.Error : string.Empty;

    private void Failed(string reason) => MessageText = Localisation.Format(PhotoManagerText.TimelineFailed, ("reason", reason));
}
