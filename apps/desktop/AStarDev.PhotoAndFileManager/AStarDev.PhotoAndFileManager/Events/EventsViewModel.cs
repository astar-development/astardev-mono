using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Albums;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Photos;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Events;

/// <summary>A year to filter by.</summary>
/// <param name="Year">The year; none for every year.</param>
/// <param name="Name">What the list shows.</param>
internal sealed record YearOption(int? Year, string Name);

/// <summary>An event or trip as the list shows it.</summary>
/// <param name="moment">The event or trip.</param>
/// <param name="title">Its name, or its places and date.</param>
/// <param name="dates">When it was.</param>
/// <param name="details">Whether it is a trip, and how many photos it holds.</param>
internal sealed partial class MomentViewModel(Moment moment, string title, string dates, string details) : ObservableObject
{
    /// <summary>The event or trip.</summary>
    public Moment Moment { get; } = moment;

    /// <summary>Its cover; none when it cannot be read.</summary>
    public PhotoTile? Cover { get; } = moment.Cover is { } cover ? new PhotoTile(cover) : null;

    /// <summary>Its name, or its places and date.</summary>
    public string Title { get; } = title;

    /// <summary>When it was.</summary>
    public string Dates { get; } = dates;

    /// <summary>Whether it is a trip, and how many photos it holds.</summary>
    public string Details { get; } = details;

    /// <summary>Whether it is an event, so it can be ticked for a merge.</summary>
    public bool IsEvent => Moment.Kind == MomentKind.Event;

    /// <summary>Whether it is ticked for a merge.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }
}

/// <summary>
/// The events screen: trips and events, newest first, filtered by year, trips only and account; one opens to show its photos.
/// The user renames it, picks its cover, splits it at a photo, merges ticked events or marks one not an event. Each correction is kept and
/// the events are worked out again at once, so later runs respect it.
/// </summary>
/// <param name="store">Reads the events and keeps the corrections.</param>
/// <param name="finder">Works the events and trips out again after a correction.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats dates and numbers.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
internal sealed partial class EventsViewModel(
    EventStore store,
    EventFinder finder,
    ThumbnailCache thumbnails,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post) : ObservableObject, IAlbumSource
{
    private readonly YearOption allYears = new(null, localisation.Get(PhotoManagerText.EventsAllYears));
    private readonly AccountOption allAccounts = new(null, localisation.Get(PhotoManagerText.AllAccounts));
    private bool showingFilters;
    private int generation;

    /// <summary>The years to choose from, every year first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<YearOption> Years { get; private set; } = [];

    /// <summary>The year shown.</summary>
    [ObservableProperty]
    public partial YearOption? SelectedYear { get; set; }

    /// <summary>Whether only trips are listed.</summary>
    [ObservableProperty]
    public partial bool TripsOnly { get; set; }

    /// <summary>The accounts to choose from, every account first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AccountOption> Accounts { get; private set; } = [];

    /// <summary>The account shown.</summary>
    [ObservableProperty]
    public partial AccountOption? SelectedAccount { get; set; }

    /// <summary>The trips and events, newest first.</summary>
    public ObservableCollection<MomentViewModel> Moments { get; } = [];

    /// <summary>The event or trip open; none while the list shows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen), nameof(IsEventOpen))]
    public partial MomentViewModel? Opened { get; private set; }

    /// <summary>Whether an event or trip is open.</summary>
    public bool IsOpen => Opened is not null;

    /// <summary>Whether an event is open, so it can be split, given a cover or marked not an event.</summary>
    public bool IsEventOpen => Opened?.IsEvent == true;

    /// <inheritdoc/>
    public string AlbumName => Opened?.Title ?? string.Empty;

    /// <inheritdoc/>
    /// <remarks>The event or trip open becomes an event or trip rule, so the album follows later corrections.</remarks>
    public AlbumRules AlbumRules => Opened?.Moment is not { } moment ? new AlbumRules()
        : moment.Kind == MomentKind.Trip ? new AlbumRules(TripId: moment.Id) : new AlbumRules(EventId: moment.Id);

    /// <inheritdoc/>
    public IReadOnlyList<Guid> AlbumItems => [];

    /// <summary>The photos of the one open, oldest first.</summary>
    public ObservableCollection<PhotoTile> Photos { get; } = [];

    /// <summary>The photo picked in the open event, for its cover or a split.</summary>
    [ObservableProperty]
    public partial PhotoTile? SelectedPhoto { get; set; }

    /// <summary>The name typed for the one open.</summary>
    [ObservableProperty]
    public partial string NameText { get; set; } = string.Empty;

    /// <summary>That there is nothing to list, or why something could not be read or saved; empty otherwise.</summary>
    [ObservableProperty]
    public partial string MessageText { get; private set; } = string.Empty;

    private MomentFilter Filter => new(SelectedYear?.Year, TripsOnly, SelectedAccount?.Id);

    /// <summary>Loads a thumbnail that came into view.</summary>
    /// <param name="tile">The photo now in view.</param>
    public void ShowThumbnail(PhotoTile tile) => _ = tile.ShowThumbnailAsync(thumbnails, images, post);

    /// <summary>Lets go of a thumbnail that scrolled out of view.</summary>
    /// <param name="tile">The photo no longer in view.</param>
    public static void HideThumbnail(PhotoTile tile) => tile.Release();

    /// <summary>Reads the filters and the list again; an answer that arrives after a newer refresh started is dropped.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        var started = ++generation;
        var years = await store.YearsAsync(cancellationToken);
        var accounts = await store.AccountsAsync(cancellationToken);
        var moments = await store.ListAsync(Filter, cancellationToken);
        if (started != generation) return;

        ShowFilters(years, accounts);
        foreach (var moment in Moments) Release(moment);
        Moments.Clear();
        _ = moments.Tap(
            read =>
            {
                foreach (var moment in read) Moments.Add(Describe(moment));
                MessageText = Moments.Count == 0 ? localisation.Get(PhotoManagerText.EventsEmpty) : string.Empty;
            },
            reason => MessageText = localisation.Format(PhotoManagerText.EventsFailed, ("reason", reason)));
    }

    /// <summary>Opens an event or trip and shows its photos.</summary>
    [RelayCommand]
    private async Task OpenAsync(MomentViewModel moment, CancellationToken cancellationToken)
    {
        CloseOpened();
        _ = (await store.PhotosAsync(moment.Moment.Kind, moment.Moment.Id, cancellationToken)).Tap(
            photos =>
            {
                (Opened, NameText) = (moment, moment.Moment.Name ?? string.Empty);
                foreach (var photo in photos) Photos.Add(new PhotoTile(photo));
            },
            reason => MessageText = localisation.Format(PhotoManagerText.EventsFailed, ("reason", reason)));
    }

    /// <summary>Goes back to the list.</summary>
    [RelayCommand]
    private void Close() => CloseOpened();

    /// <summary>Saves the typed name for the one open; a blank name goes back to its places and dates.</summary>
    [RelayCommand]
    private Task RenameAsync(CancellationToken cancellationToken)
        => Opened is { } opened ? CorrectAsync(store.RenameAsync(opened.Moment.Kind, opened.Moment.Id, NameText, cancellationToken), opened.Moment, cancellationToken) : Task.CompletedTask;

    /// <summary>Makes the picked photo the open event's cover.</summary>
    [RelayCommand]
    private Task SetCoverAsync(CancellationToken cancellationToken)
        => Opened is { IsEvent: true } opened && SelectedPhoto is { } photo
            ? CorrectAsync(store.SetCoverAsync(opened.Moment.Id, photo.ItemId, cancellationToken), opened.Moment, cancellationToken)
            : Task.CompletedTask;

    /// <summary>Splits the open event before the picked photo, which starts the new event.</summary>
    [RelayCommand]
    private async Task SplitAsync(CancellationToken cancellationToken)
    {
        if (Opened is not { IsEvent: true } opened || SelectedPhoto is not { } photo) return;

        await CorrectAsync(await store.SplitAsync(opened.Moment.Id, photo.ItemId, cancellationToken) is Fail<long, string> failed ? failed.Error : Unit.Instance, opened.Moment, cancellationToken);
    }

    /// <summary>Marks the open event not an event and goes back to the list.</summary>
    [RelayCommand]
    private async Task MarkNotAnEventAsync(CancellationToken cancellationToken)
    {
        if (Opened is not { IsEvent: true } opened) return;

        CloseOpened();
        await CorrectAsync(store.MarkNotAnEventAsync(opened.Moment.Id, cancellationToken), null, cancellationToken);
    }

    /// <summary>Merges the ticked events into the earliest of them.</summary>
    [RelayCommand]
    private async Task MergeAsync(CancellationToken cancellationToken)
    {
        var ticked = Moments.Where(moment => moment is { IsEvent: true, IsChecked: true }).Select(moment => moment.Moment.Id).ToList();
        if (ticked.Count < 2) return;

        await CorrectAsync(await store.MergeAsync(ticked, cancellationToken) is Fail<long, string> failed ? failed.Error : Unit.Instance, null, cancellationToken);
    }

    partial void OnSelectedYearChanged(YearOption? value)
    {
        if (!showingFilters) RefreshCommand.Execute(null);
    }

    partial void OnTripsOnlyChanged(bool value) => RefreshCommand.Execute(null);

    partial void OnSelectedAccountChanged(AccountOption? value)
    {
        if (!showingFilters) RefreshCommand.Execute(null);
    }

    private async Task CorrectAsync(Task<Result<Unit, string>> saving, Moment? reopen, CancellationToken cancellationToken)
        => await CorrectAsync(await saving, reopen, cancellationToken);

    private async Task CorrectAsync(Result<Unit, string> saved, Moment? reopen, CancellationToken cancellationToken)
    {
        if (saved is Fail<Unit, string> failed)
        {
            MessageText = localisation.Format(PhotoManagerText.EventsSaveFailed, ("reason", failed.Error));
            return;
        }

        _ = await finder.RunAsync(cancellationToken);
        await RefreshAsync(cancellationToken);
        if (reopen is not null && Moments.FirstOrDefault(moment => moment.Moment.Kind == reopen.Kind && moment.Moment.Id == reopen.Id) is { } again) await OpenAsync(again, cancellationToken);
    }

    private void CloseOpened()
    {
        foreach (var photo in Photos) photo.Release();
        Photos.Clear();
        (Opened, SelectedPhoto, NameText) = (null, null, string.Empty);
    }

    private static void Release(MomentViewModel moment) => moment.Cover?.Release();

    private void ShowFilters(Result<IReadOnlyList<int>, string> years, Result<IReadOnlyList<AccountOption>, string> accounts)
    {
        showingFilters = true;
        var (year, account) = (SelectedYear?.Year, SelectedAccount?.Id);
        _ = years.Tap(read => Years = [allYears, .. read.Select(value => new YearOption(value, value.ToString(culture)))]);
        _ = accounts.Tap(read => Accounts = [allAccounts, .. read]);
        SelectedYear = Years.FirstOrDefault(option => option.Year == year) ?? allYears;
        SelectedAccount = Accounts.FirstOrDefault(option => option.Id == account) ?? allAccounts;
        showingFilters = false;
    }

    private MomentViewModel Describe(Moment moment)
    {
        var dates = moment.Start.Date == moment.End.Date
            ? moment.Start.ToString("D", culture)
            : localisation.Format(PhotoManagerText.EventsDateRange, ("start", moment.Start.ToString("D", culture)), ("end", moment.End.ToString("D", culture)));
        var when = moment.Kind == MomentKind.Trip ? moment.Start.ToString("Y", culture) : moment.Start.ToString("D", culture);
        var title = moment.Name ?? (moment.Places.Length == 0 ? when : $"{moment.Places}, {when}");
        var photos = localisation.Format(PhotoManagerText.EventsPhotoCount, ("count", moment.PhotoCount.ToString("N0", culture)));
        var details = moment.Kind == MomentKind.Trip ? $"{localisation.Get(PhotoManagerText.EventsTrip)} · {photos}" : photos;

        return new MomentViewModel(moment, title, dates, details);
    }
}
