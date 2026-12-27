using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Places;
using AStarDev.PhotoAndFileManager.Photos;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Memories;

/// <summary>One heading of the memories view and its photos.</summary>
/// <param name="Heading">Such as "8 years ago, Spain".</param>
/// <param name="Photos">The photos, oldest taken first.</param>
internal sealed record MemorySection(string Heading, IReadOnlyList<PhotoTile> Photos);

/// <summary>
/// The day's memories, the app's opening view: on this day in earlier years grouped by year, then a few favourites and forgotten photos, as <see cref="MemoryPicker.TodayAsync"/> picks them.
/// The selection stays the same all day; <see cref="RefreshCommand"/> asks for another. A photo opens in the shared viewer, where it can be starred or hidden.
/// Each heading names the most common place among its photos: the place tag, else the town nearest the photo's GPS position.
/// </summary>
/// <param name="picker">Picks the day's photos.</param>
/// <param name="gazetteer">Names the town nearest a photo's GPS position.</param>
/// <param name="time">Today, for how many years ago a photo was taken.</param>
/// <param name="marks">Stores the favourites and the photos never to be shown.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="folders">Opens the folder that holds a photo.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats dates and place names.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
/// <param name="count">The most photos shown.</param>
internal sealed partial class MemoriesViewModel(
    MemoryPicker picker,
    Gazetteer gazetteer,
    TimeProvider time,
    PhotoMarkStore marks,
    ThumbnailCache thumbnails,
    IFolderOpener folders,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post,
    int count = MemoriesViewModel.DefaultCount) : PhotoListViewModel(marks, thumbnails, folders, localisation, culture, images, post)
{
    /// <summary>How many photos are shown unless told otherwise.</summary>
    public const int DefaultCount = 24;

    private readonly List<PhotoTile> tiles = [];
    private int refresh;

    /// <summary>The headings and their photos, in order.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<MemorySection> Sections { get; private set; } = [];

    /// <inheritdoc/>
    protected override IList<PhotoTile> ViewerPhotos => tiles;

    // Takes no token: a second load would cancel the first, which then throws on the UI thread.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task LoadAsync()
    {
        var asked = refresh;
        var picked = await picker.TodayAsync(count, refresh, CancellationToken.None);
        var favourites = await Marks.FavouritesAsync(CancellationToken.None);
        var places = await picker.PlacesAsync([.. picked.Match(groups => groups.SelectMany(group => group.Photos).Select(photo => photo.ItemId), _ => [])], CancellationToken.None);
        var loaded = await picked.Bind(groups => favourites.Bind(starred => places.Map(tags => (groups, starred, tags))))
            .MapAsync(found => Task.Run(() => Build(found.groups, found.starred, found.tags), CancellationToken.None));

        // Another selection was asked for meanwhile; that one shows.
        if (asked != refresh) return;

        _ = loaded.Tap(Show, reason => MessageText = Localisation.Format(PhotoManagerText.MemoriesFailed, ("reason", reason)));

        // A failure here only lets these photos be picked again sooner, so it is not worth a message.
        if (tiles.Count > 0) _ = await picker.MarkShownAsync([.. tiles.Select(tile => tile.ItemId)], CancellationToken.None);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task RefreshAsync()
    {
        refresh++;

        return LoadAsync();
    }

    private void Show(IReadOnlyList<MemorySection> sections)
    {
        Close();
        foreach (var tile in tiles) tile.Release();
        tiles.Clear();
        tiles.AddRange(sections.SelectMany(section => section.Photos));
        Sections = sections;
        MessageText = tiles.Count == 0 ? Localisation.Get(PhotoManagerText.MemoriesEmpty) : string.Empty;
        foreach (var tile in tiles) _ = ShowThumbnailAsync(tile);
    }

    // Off the UI thread: the first place lookup reads the gazetteer.
    private List<MemorySection> Build(IReadOnlyList<MemoryGroup> groups, IReadOnlySet<Guid> favourites, Dictionary<Guid, string> places)
        => [.. groups.Select(group => new MemorySection(Heading(group, places), [.. group.Photos.Select(photo => new PhotoTile(photo) { IsFavourite = favourites.Contains(photo.ItemId) })]))];

    private string Heading(MemoryGroup group, Dictionary<Guid, string> places)
    {
        var yearsAgo = time.GetLocalNow().Year - group.Year;
        var year = group.Year?.ToString(CultureInfo.InvariantCulture);
        var when = (group.Source, year) switch
        {
            (MemorySource.OnThisDay, not null) when yearsAgo == 1 => Localisation.Get(PhotoManagerText.MemoriesYearAgo),
            (MemorySource.OnThisDay, not null) => Localisation.Format(PhotoManagerText.MemoriesYearsAgo, ("years", yearsAgo)),
            (MemorySource.TripAgo, not null) when yearsAgo == 1 => Localisation.Get(PhotoManagerText.MemoriesTripYearAgo),
            (MemorySource.TripAgo, not null) => Localisation.Format(PhotoManagerText.MemoriesTripYearsAgo, ("years", yearsAgo)),
            (MemorySource.Favourite, null) => Localisation.Get(PhotoManagerText.MemoriesFavourites),
            (MemorySource.Favourite, _) => Localisation.Format(PhotoManagerText.MemoriesFavouritesFrom, ("year", year)),
            (_, null) => Localisation.Get(PhotoManagerText.MemoriesForgotten),
            _ => Localisation.Format(PhotoManagerText.MemoriesForgottenFrom, ("year", year))
        };

        return MostCommonPlace(group.Photos, places) is { } place ? Localisation.Format(PhotoManagerText.MemoriesHeadingWithPlace, ("when", when), ("place", place)) : when;
    }

    // The first of the most common, in the photos' order, wins a tie.
    private string? MostCommonPlace(IReadOnlyList<Photo> photos, Dictionary<Guid, string> places)
        => photos.Select(photo => Place(photo, places)).OfType<string>().GroupBy(place => place, StringComparer.Ordinal).MaxBy(same => same.Count())?.Key;

    private string? Place(Photo photo, Dictionary<Guid, string> places)
        => places.GetValueOrDefault(photo.ItemId) is { } tag ? Culture.TextInfo.ToTitleCase(tag)
            : photo is { Latitude: { } latitude, Longitude: { } longitude } ? gazetteer.Nearest(latitude, longitude).ToNullable()
            : null;
}
