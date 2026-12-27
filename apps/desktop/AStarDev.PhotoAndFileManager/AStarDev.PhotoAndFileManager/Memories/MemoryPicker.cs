using System.Globalization;
using System.Linq.Expressions;
using System.Text.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Places;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Memories;

/// <summary>Why a photo was picked to rediscover.</summary>
internal enum MemorySource
{
    /// <summary>Taken on this day, or within <see cref="MemorySettings.WidenDays"/> of it when the day itself is thin, in an earlier year.</summary>
    OnThisDay,

    /// <summary>Taken on a trip, in an earlier year, that was under way on this day or within <see cref="MemorySettings.WidenDays"/> of it.</summary>
    TripAgo,

    /// <summary>Starred by the user.</summary>
    Favourite,

    /// <summary>Taken, and not shown, for at least <see cref="MemorySettings.ForgottenDays"/>.</summary>
    Forgotten
}

/// <summary>How the memory picker chooses photos, kept in the photo index database under <c>Memories:</c> keys.</summary>
/// <param name="OnThisDayWeight">How often, relative to the other weights, a pick is drawn from <see cref="MemorySource.OnThisDay"/>; 0 never draws from it.</param>
/// <param name="FavouriteWeight">How often a pick is drawn from <see cref="MemorySource.Favourite"/>.</param>
/// <param name="ForgottenWeight">How often a pick is drawn from <see cref="MemorySource.Forgotten"/>.</param>
/// <param name="ThinBelow">On this day is widened to <see cref="WidenDays"/> either side when the day itself has fewer photos than this.</param>
/// <param name="WidenDays">How many days either side of today a thin on this day takes in.</param>
/// <param name="ForgottenDays">How long a photo must not have been taken or shown to count as forgotten.</param>
/// <param name="RepeatAvoidDays">How long after being shown a photo is not picked again.</param>
/// <param name="MinimumMegapixels">The smallest photo picked, in millions of pixels; a photo of unknown size is never picked.</param>
/// <param name="ExcludedCategories">Categories whose photos are never picked, such as <c>Document</c>; matched ignoring case.</param>
internal sealed record MemorySettings(
    int OnThisDayWeight,
    int FavouriteWeight,
    int ForgottenWeight,
    int ThinBelow,
    int WidenDays,
    int ForgottenDays,
    int RepeatAvoidDays,
    double MinimumMegapixels,
    IReadOnlyList<string> ExcludedCategories)
{
    /// <summary>
    /// On this day, favourites and forgotten weighted 3, 2 and 1; on this day widened by 3 days when the day has fewer than 5 photos; forgotten after a year;
    /// no repeat for 30 days; at least 1 megapixel; and none of the document categories, which take in images kept in document or code folders.
    /// </summary>
    public static MemorySettings Default { get; } = new(3, 2, 1, 5, 3, 365, 30, 1.0, ["Document", "Pdf", "Spreadsheet", "Presentation", "Code"]);

    /// <inheritdoc/>
    public bool Equals(MemorySettings? other)
        => other is not null && (OnThisDayWeight, FavouriteWeight, ForgottenWeight, ThinBelow, WidenDays, ForgottenDays, RepeatAvoidDays, MinimumMegapixels)
            == (other.OnThisDayWeight, other.FavouriteWeight, other.ForgottenWeight, other.ThinBelow, other.WidenDays, other.ForgottenDays, other.RepeatAvoidDays, other.MinimumMegapixels)
           && ExcludedCategories.SequenceEqual(other.ExcludedCategories);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(OnThisDayWeight, FavouriteWeight, ForgottenWeight, ThinBelow, WidenDays, ForgottenDays, RepeatAvoidDays, MinimumMegapixels);
}

/// <summary>One photo picked, and why.</summary>
/// <param name="Photo">The photo; its <see cref="Photo.LocalPath"/> is set.</param>
/// <param name="Source">Why it was picked.</param>
internal sealed record MemoryPick(Photo Photo, MemorySource Source);

/// <summary>The photos of a day's selection that share a source and the year they were taken.</summary>
/// <param name="Source">Why they were picked.</param>
/// <param name="Year">The year they were taken; <see langword="null"/> when unknown.</param>
/// <param name="Photos">The photos, oldest taken first.</param>
internal sealed record MemoryGroup(MemorySource Source, int? Year, IReadOnlyList<Photo> Photos);

/// <summary>Filters a caller can add to <see cref="MemoryPicker.PickOneAsync"/>, such as the wallpaper's. Each runs in SQL.</summary>
internal static class MemoryFilters
{
    /// <summary>Photos wider than tall as displayed, after the EXIF orientation (5 to 8 turn the photo a quarter).</summary>
    public static Expression<Func<Photo, bool>> Landscape { get; } = photo => photo.Orientation >= 5 && photo.Orientation <= 8 ? photo.Height > photo.Width : photo.Width > photo.Height;

    /// <summary>Photos at least <paramref name="width"/> by <paramref name="height"/> pixels as displayed, after the EXIF orientation.</summary>
    public static Expression<Func<Photo, bool>> AtLeast(int width, int height)
        => photo => photo.Orientation >= 5 && photo.Orientation <= 8 ? photo.Height >= width && photo.Width >= height : photo.Width >= width && photo.Height >= height;

    /// <summary>Photos in none of <paramref name="folders"/>, nor in any folder below them; matched on whole folder names, with case.</summary>
    /// <param name="folders">Full folder paths, with or without a trailing slash.</param>
    public static Expression<Func<Photo, bool>> OutsideFolders(IReadOnlyList<string> folders)
    {
        // The slash after each folder makes /photos/Private miss /photos/Private Holidays.
        var prefixes = folders.Select(folder => Path.TrimEndingDirectorySeparator(folder) + "/").ToList();

        return photo => !prefixes.Any(prefix => photo.LocalPath!.StartsWith(prefix));
    }
}

/// <summary>
/// Picks photos to rediscover from the photo index, for the daily memories view and the wallpaper. Three sources are drawn from by weight: on this day, favourites and forgotten.
/// Never picked: a photo not on disk, in a folder named Screenshots (any case), marked never show, under the minimum size or of unknown size, in an excluded category, or shown within the repeat window.
/// Only one photo of a set of exact copies, of similar photos or of a burst is picked (the stored similar pairs, merged into sets).
/// Each source's eligible item ids are read in item id order and drawn from with a seeded <see cref="Random"/>, so a given seed and index always give the same picks.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="time">Today, and when photos are shown.</param>
/// <param name="random">Draws <see cref="PickOneAsync"/>'s photo; the day's selection uses a random seeded from the date instead.</param>
internal sealed class MemoryPicker(PhotoDatabase database, TimeProvider time, Random random)
{
    private const string Prefix = "Memories:";

    // A folder of the path, never the file name, as the slash after it is required; SQLite's LIKE ignores ASCII case. KeeperRules.InSecondHandFolder matches folders the same way, in memory.
    private const string ScreenshotsFolder = "%/Screenshots/%";

    /// <summary>The settings in force: those saved, else <see cref="MemorySettings.Default"/>.</summary>
    /// <returns>The settings; or why the photo index could not be read.</returns>
    public Task<Result<MemorySettings, string>> SettingsAsync(CancellationToken cancellationToken) => database.ReadAsync(LoadSettingsAsync, cancellationToken);

    /// <summary>Saves the settings.</summary>
    /// <param name="settings">The new settings.</param>
    /// <returns>The settings saved; or why they are out of range or could not be saved.</returns>
    public Task<Result<MemorySettings, string>> SaveSettingsAsync(MemorySettings settings, CancellationToken cancellationToken)
    {
        if (Invalid(settings) is { } reason) return Task.FromResult<Result<MemorySettings, string>>(reason);

        return database.ReadAsync(async (context, token) =>
        {
            var saved = await context.Settings.Where(setting => setting.Key.StartsWith(Prefix)).ToDictionaryAsync(setting => setting.Key, token);
            foreach (var (key, value) in Values(settings))
            {
                if (!saved.TryGetValue(Prefix + key, out var setting)) setting = context.Settings.Add(new PhotoIndexSetting { Key = Prefix + key }).Entity;
                setting.Value = value;
            }

            _ = await context.SaveChangesAsync(token);

            return settings;
        }, cancellationToken);
    }

    /// <summary>
    /// Today's selection, grouped by source and then by the year taken, newest year first. The same <paramref name="count"/> and <paramref name="refresh"/> give the same selection all day,
    /// as the draw is seeded from the local date and photos shown today do not count against it; another <paramref name="refresh"/> gives another selection.
    /// </summary>
    /// <param name="count">The most photos to pick; fewer when not enough are eligible.</param>
    /// <param name="refresh">0 for the day's first selection; 1, 2 and so on for each refresh.</param>
    /// <returns>The groups; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<MemoryGroup>, string>> TodayAsync(int count, int refresh, CancellationToken cancellationToken)
    {
        var today = time.GetLocalNow();
        var midnight = new DateTimeOffset(today.Date, today.Offset);
        var seeded = new Random((DateOnly.FromDateTime(today.Date).DayNumber * 1_000) + refresh);

        // SQLite blocks the thread it runs on, and the screen asks from the UI thread.
        return Task.Run(() => database.ReadAsync<IReadOnlyList<MemoryGroup>>(async (context, token) =>
            [.. (await PickAsync(context, count, seeded, midnight, [], true, token))
                .GroupBy(pick => (pick.Source, pick.Photo.DateTaken?.Year))
                .OrderBy(group => group.Key.Source).ThenByDescending(group => group.Key.Year)
                .Select(group => new MemoryGroup(group.Key.Source, group.Key.Year, [.. group.Select(pick => pick.Photo).OrderBy(photo => photo.DateTaken)]))], cancellationToken), cancellationToken);
    }

    /// <summary>One photo, such as for the wallpaper, that also passes every one of <paramref name="filters"/>, such as <see cref="MemoryFilters.Landscape"/>.</summary>
    /// <param name="filters">Extra conditions the photo must meet; they run in SQL.</param>
    /// <returns>The photo, or none when no photo is eligible; or why the photo index could not be read.</returns>
    public Task<Result<Option<MemoryPick>, string>> PickOneAsync(IReadOnlyList<Expression<Func<Photo, bool>>> filters, CancellationToken cancellationToken)
        => PickOneAsync(filters, true, cancellationToken);

    /// <summary>One photo as <see cref="PickOneAsync(IReadOnlyList{Expression{Func{Photo, bool}}}, CancellationToken)"/> picks it, optionally ignoring when memories last showed it.</summary>
    /// <param name="filters">Extra conditions the photo must meet; they run in SQL.</param>
    /// <param name="avoidShown">Whether a photo shown within the repeat window is skipped; the wallpaper passes <see langword="false"/> and applies its own window.</param>
    /// <returns>The photo, or none when no photo is eligible; or why the photo index could not be read.</returns>
    public Task<Result<Option<MemoryPick>, string>> PickOneAsync(IReadOnlyList<Expression<Func<Photo, bool>>> filters, bool avoidShown, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) => (await PickAsync(context, 1, random, null, filters, avoidShown, token)) is [var pick] ? Option.Some(pick) : Option.None<MemoryPick>(), cancellationToken);

    /// <summary>The place each photo is tagged with: its first active term, in alphabetical order, of the <see cref="PlaceTagSender.Category"/> category. A photo without one is left out.</summary>
    /// <param name="itemIds">CloudSync's item ids of the photos.</param>
    /// <returns>The place of each photo; or why the photo index could not be read.</returns>
    public Task<Result<Dictionary<Guid, string>, string>> PlacesAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
        => database.ReadAsync((context, token) =>
            (from tag in context.FileTags
             join file in context.SearchableFiles on tag.FileKey equals file.FileKey
             join category in context.Categories on tag.Term.CategoryId equals category.Id
             where itemIds.Contains(file.ItemId) && tag.Term.Status == TermStatus.Active && category.Name == PlaceTagSender.Category
             group tag.Term.Text by file.ItemId into places
             select new { ItemId = places.Key, Place = places.Min()! }).ToDictionaryAsync(row => row.ItemId, row => row.Place, token), cancellationToken);

    /// <summary>Records that the photos were shown now, so they are not picked again within the repeat window.</summary>
    /// <param name="itemIds">CloudSync's item ids of the photos shown.</param>
    /// <returns><see cref="Unit"/>; or why the photo index could not be written.</returns>
    public Task<Result<Unit, string>> MarkShownAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();

        return database.ReadAsync(async (context, token) =>
        {
            _ = await context.Photos.Where(photo => itemIds.Contains(photo.ItemId)).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.LastShownUtc, now), token);

            return Unit.Instance;
        }, cancellationToken);
    }

    // For the day's selection countsBefore is local midnight: every cutoff is measured from it, not from the time of day, and a show since it does not count,
    // so no photo joins or leaves the selection as the day goes on.
    private async Task<List<MemoryPick>> PickAsync(PhotoIndexDbContext context, int count, Random draw, DateTimeOffset? countsBefore, IReadOnlyList<Expression<Func<Photo, bool>>> filters, bool avoidShown, CancellationToken cancellationToken)
    {
        var settings = await LoadSettingsAsync(context, cancellationToken);
        var now = countsBefore ?? time.GetUtcNow();
        var today = countsBefore?.DateTime ?? time.GetLocalNow().DateTime;
        var eligible = Eligible(context, settings, avoidShown ? now.AddDays(-settings.RepeatAvoidDays) : null, countsBefore ?? DateTimeOffset.MaxValue);
        eligible = filters.Aggregate(eligible, (query, filter) => query.Where(filter));

        var excluded = await ExcludedAsync(context, settings, cancellationToken);

        var pools = new List<(MemorySource Source, int Weight, List<Guid> Ids)>
        {
            (MemorySource.OnThisDay, settings.OnThisDayWeight, settings.OnThisDayWeight == 0 ? [] : await OnThisDayAsync(eligible, excluded, settings, today, cancellationToken)),

            // Trips ago share on this day's weight: both look back to this time of year.
            (MemorySource.TripAgo, settings.OnThisDayWeight, settings.OnThisDayWeight == 0 ? [] : await TripAgoAsync(context, eligible, excluded, settings, today, cancellationToken)),
            (MemorySource.Favourite, settings.FavouriteWeight, settings.FavouriteWeight == 0 ? [] : await IdsAsync(eligible.Where(photo => context.PhotoMarks.Any(mark => mark.ItemId == photo.ItemId && mark.Favourite)), excluded, cancellationToken)),
            (MemorySource.Forgotten, settings.ForgottenWeight, settings.ForgottenWeight == 0 ? [] : await IdsAsync(Forgotten(eligible, settings, now, today, countsBefore ?? DateTimeOffset.MaxValue, avoidShown), excluded, cancellationToken))
        };
        var sets = await SimilarSetsAsync(context, cancellationToken);
        var picks = new List<MemoryPick>();
        var (picked, contents, setsPicked) = (new HashSet<Guid>(), new HashSet<string>(StringComparer.Ordinal), new HashSet<Guid>());
        while (picks.Count < count && pools.Where(pool => pool.Weight > 0 && pool.Ids.Count > 0).ToList() is { Count: > 0 } live)
        {
            var roll = draw.Next(live.Sum(pool => pool.Weight));
            var (source, _, ids) = live.First(pool => (roll -= pool.Weight) < 0);
            var at = draw.Next(ids.Count);
            var itemId = ids[at];
            (ids[at], ids[^1]) = (ids[^1], ids[at]);
            ids.RemoveAt(ids.Count - 1);
            if (!picked.Add(itemId)) continue;

            // shortcut: one query per draw, so a pool thick with copies and bursts costs a query per one skipped; read candidates in batches if that shows.
            var photo = await context.Photos.AsNoTracking().SingleAsync(row => row.ItemId == itemId, cancellationToken);
            var content = photo.LocalHash is null ? photo.LocalPath! : $"{photo.Size}:{photo.LocalHash}";
            if (!contents.Add(content) || !setsPicked.Add(sets.Root(itemId))) continue;

            picks.Add(new MemoryPick(photo, source));
        }

        return picks;
    }

    private static IQueryable<Photo> Eligible(PhotoIndexDbContext context, MemorySettings settings, DateTimeOffset? avoidFrom, DateTimeOffset countsBefore)
    {
        var minimumPixels = (long)Math.Ceiling(settings.MinimumMegapixels * 1_000_000);

        var eligible = context.Photos.AsNoTracking()
            .Where(photo => photo.LocalPath != null && !photo.IsVideo && photo.Width != null && photo.Height != null && (long)photo.Width.Value * photo.Height.Value >= minimumPixels)
            .Where(photo => !context.PhotoMarks.Any(mark => mark.ItemId == photo.ItemId && mark.NeverShow))
            .Where(photo => !EF.Functions.Like(photo.LocalPath!, ScreenshotsFolder));

        return avoidFrom is null ? eligible : eligible.Where(photo => photo.LastShownUtc == null || photo.LastShownUtc < avoidFrom || photo.LastShownUtc >= countsBefore);
    }

    // Read once for every source: working it out inside each query takes seconds in a large library.
    private static async Task<HashSet<Guid>> ExcludedAsync(PhotoIndexDbContext context, MemorySettings settings, CancellationToken cancellationToken)
    {
        var names = settings.ExcludedCategories.ToList();

        return [.. await (from category in context.Categories
                          join tag in context.FileTags on category.Id equals tag.Term.CategoryId
                          join file in context.SearchableFiles on tag.FileKey equals file.FileKey
                          where names.Contains(category.Name) && tag.Term.Status == TermStatus.Active
                          select file.ItemId).ToListAsync(cancellationToken)];
    }

    private static async Task<List<Guid>> OnThisDayAsync(IQueryable<Photo> eligible, HashSet<Guid> excluded, MemorySettings settings, DateTime today, CancellationToken cancellationToken)
    {
        var onTheDay = await IdsAsync(OnDays(eligible, today, 0), excluded, cancellationToken);

        return onTheDay.Count >= settings.ThinBelow ? onTheDay : await IdsAsync(OnDays(eligible, today, settings.WidenDays), excluded, cancellationToken);
    }

    private static async Task<List<Guid>> TripAgoAsync(PhotoIndexDbContext context, IQueryable<Photo> eligible, HashSet<Guid> excluded, MemorySettings settings, DateTime today, CancellationToken cancellationToken)
    {
        var (from, to) = (today.Date.AddDays(-settings.WidenDays), today.Date.AddDays(settings.WidenDays + 1));
        var trips = await context.Trips.AsNoTracking().Where(trip => trip.Start.Year < today.Year).Select(trip => new { trip.Id, trip.Start, trip.End }).ToListAsync(cancellationToken);
        var under = trips.Where(trip => trip.Start.AddYears(today.Year - trip.Start.Year) < to && trip.End.AddYears(today.Year - trip.Start.Year) >= from).Select(trip => (long?)trip.Id).ToList();

        return under.Count == 0 ? [] : await IdsAsync(eligible.Where(photo => context.Events.Any(photoEvent => photoEvent.Id == photo.EventId && !photoEvent.NotAnEvent && under.Contains(photoEvent.TripId))), excluded, cancellationToken);
    }

    // Days are matched as month * 100 + day, so a window across the end of a month or a year takes in the right days of every earlier year.
    private static IQueryable<Photo> OnDays(IQueryable<Photo> eligible, DateTime today, int widen)
    {
        var days = Enumerable.Range(-widen, (2 * widen) + 1).Select(offset => today.AddDays(offset)).Select(day => (day.Month * 100) + day.Day).ToList();
        var year = today.Year;

        return eligible.Where(photo => photo.DateTaken != null && photo.DateTaken.Value.Year < year && days.Contains((photo.DateTaken.Value.Month * 100) + photo.DateTaken.Value.Day));
    }

    // Without avoidShown, as for the wallpaper, forgotten means taken long ago: when the memories last showed the photo does not count.
    private static IQueryable<Photo> Forgotten(IQueryable<Photo> eligible, MemorySettings settings, DateTimeOffset now, DateTime today, DateTimeOffset countsBefore, bool avoidShown)
    {
        var shownBefore = now.AddDays(-settings.ForgottenDays);
        var takenBefore = today.AddDays(-settings.ForgottenDays);

        var taken = eligible.Where(photo => photo.DateTaken != null && photo.DateTaken < takenBefore);

        return avoidShown ? taken.Where(photo => photo.LastShownUtc == null || photo.LastShownUtc < shownBefore || photo.LastShownUtc >= countsBefore) : taken;
    }

    private static async Task<List<Guid>> IdsAsync(IQueryable<Photo> photos, HashSet<Guid> excluded, CancellationToken cancellationToken)
    {
        var ids = await photos.OrderBy(photo => photo.ItemId).Select(photo => photo.ItemId).ToListAsync(cancellationToken);
        _ = ids.RemoveAll(excluded.Contains);

        return ids;
    }

    // shortcut: every stored pair is read and merged on each pick, which takes milliseconds for tens of thousands of pairs; cache the sets if picks get slow.
    private static async Task<SimilarSets> SimilarSetsAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        var sets = new SimilarSets();
        foreach (var pair in await context.SimilarPairs.AsNoTracking().ToListAsync(cancellationToken)) sets.Join(pair.FirstItemId, pair.SecondItemId);

        return sets;
    }

    private static async Task<MemorySettings> LoadSettingsAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        var saved = await context.Settings.AsNoTracking().Where(setting => setting.Key.StartsWith(Prefix)).ToDictionaryAsync(setting => setting.Key[Prefix.Length..], setting => setting.Value, cancellationToken);
        var fallback = MemorySettings.Default;
        int Read(string key, int value) => saved.TryGetValue(key, out var text) && int.TryParse(text, CultureInfo.InvariantCulture, out var number) ? number : value;

        return new MemorySettings(
            Read(nameof(MemorySettings.OnThisDayWeight), fallback.OnThisDayWeight),
            Read(nameof(MemorySettings.FavouriteWeight), fallback.FavouriteWeight),
            Read(nameof(MemorySettings.ForgottenWeight), fallback.ForgottenWeight),
            Read(nameof(MemorySettings.ThinBelow), fallback.ThinBelow),
            Read(nameof(MemorySettings.WidenDays), fallback.WidenDays),
            Read(nameof(MemorySettings.ForgottenDays), fallback.ForgottenDays),
            Read(nameof(MemorySettings.RepeatAvoidDays), fallback.RepeatAvoidDays),
            saved.TryGetValue(nameof(MemorySettings.MinimumMegapixels), out var megapixels) && double.TryParse(megapixels, CultureInfo.InvariantCulture, out var minimum) ? minimum : fallback.MinimumMegapixels,
            saved.TryGetValue(nameof(MemorySettings.ExcludedCategories), out var categories) ? JsonSerializer.Deserialize<List<string>>(categories) ?? [] : fallback.ExcludedCategories);
    }

    private static IEnumerable<(string Key, string Value)> Values(MemorySettings settings)
    {
        yield return (nameof(MemorySettings.OnThisDayWeight), settings.OnThisDayWeight.ToString(CultureInfo.InvariantCulture));
        yield return (nameof(MemorySettings.FavouriteWeight), settings.FavouriteWeight.ToString(CultureInfo.InvariantCulture));
        yield return (nameof(MemorySettings.ForgottenWeight), settings.ForgottenWeight.ToString(CultureInfo.InvariantCulture));
        yield return (nameof(MemorySettings.ThinBelow), settings.ThinBelow.ToString(CultureInfo.InvariantCulture));
        yield return (nameof(MemorySettings.WidenDays), settings.WidenDays.ToString(CultureInfo.InvariantCulture));
        yield return (nameof(MemorySettings.ForgottenDays), settings.ForgottenDays.ToString(CultureInfo.InvariantCulture));
        yield return (nameof(MemorySettings.RepeatAvoidDays), settings.RepeatAvoidDays.ToString(CultureInfo.InvariantCulture));
        yield return (nameof(MemorySettings.MinimumMegapixels), settings.MinimumMegapixels.ToString(CultureInfo.InvariantCulture));
        yield return (nameof(MemorySettings.ExcludedCategories), JsonSerializer.Serialize(settings.ExcludedCategories));
    }

    private static string? Invalid(MemorySettings settings)
    {
        if (new[] { settings.OnThisDayWeight, settings.FavouriteWeight, settings.ForgottenWeight }.Any(weight => weight < 0)) return "A weight cannot be negative.";
        if (settings.OnThisDayWeight + settings.FavouriteWeight + settings.ForgottenWeight == 0) return "At least one source needs a weight above 0.";
        if (settings.ThinBelow < 0 || settings.WidenDays is < 0 or > 15) return "On this day must widen by 0 to 15 days, below a count of 0 or more.";
        if (settings.ForgottenDays < 0 || settings.RepeatAvoidDays < 0) return "The forgotten and repeat periods cannot be negative.";

        return settings.MinimumMegapixels is < 0 or > 1_000 || double.IsNaN(settings.MinimumMegapixels) ? "The minimum size must be 0 to 1,000 megapixels." : null;
    }

    /// <summary>Photos joined by stored similar pairs into sets (union-find); a photo in no pair is a set of its own.</summary>
    private sealed class SimilarSets
    {
        private readonly Dictionary<Guid, Guid> parents = [];

        public void Join(Guid first, Guid second)
        {
            var (a, b) = (Root(first), Root(second));
            if (a != b) parents[a] = b;
        }

        public Guid Root(Guid itemId)
        {
            while (parents.TryGetValue(itemId, out var parent) && parent != itemId) itemId = parent;

            return itemId;
        }
    }
}
