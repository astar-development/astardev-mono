using System.Text.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Albums;

/// <summary>An album as the albums screen lists it.</summary>
/// <param name="Id">The album.</param>
/// <param name="Name">Its name.</param>
/// <param name="Rules">What it holds.</param>
/// <param name="Count">How many photos it holds.</param>
/// <param name="Cover">Its newest photo; none when it is empty.</param>
internal sealed record AlbumSummary(long Id, string Name, AlbumRules Rules, int Count, Photo? Cover);

/// <summary>
/// Keeps albums in the photo index: rules plus photos added or left out by hand. Membership is worked out on demand;
/// each album's count is cached and counted again when the photo index changes.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="time">Today, for "on this day" rules.</param>
internal sealed class AlbumStore(PhotoDatabase database, TimeProvider time)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Every album, by name, with its count and cover.</summary>
    /// <returns>The albums; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<AlbumSummary>, string>> ListAsync(CancellationToken cancellationToken)
        // SQLite blocks the thread it runs on, and the screen asks from the UI thread.
        => Task.Run(() => database.ReadAsync<IReadOnlyList<AlbumSummary>>(async (context, token) =>
        {
            var stamp = await StampAsync(context, token);
            var albums = await context.Albums.OrderBy(album => album.Name).ToListAsync(token);
            var summaries = new List<AlbumSummary>();
            foreach (var album in albums)
            {
                var members = Members(context, album);
                var rules = Rules(album);
                // shortcut: a tag taken off one photo and put on another leaves the number as it was, so the count can lag until anything else changes; count each time if that shows.
                var current = $"{stamp}:{await rules.TagCountAsync(context, token)}";
                if (album.CountStamp != current) (album.CachedCount, album.CountStamp) = (await members.CountAsync(token), current);
                var cover = await members.AsNoTracking().OrderByDescending(photo => photo.TimelineDate).ThenBy(photo => photo.ItemId).FirstOrDefaultAsync(token);
                summaries.Add(new AlbumSummary(album.Id, album.Name, rules, album.CachedCount, cover));
            }

            _ = await context.SaveChangesAsync(token);

            return summaries;
        }, cancellationToken), cancellationToken);

    /// <summary>The named people, by name, for person rules.</summary>
    /// <returns>Each person's id and name; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<(Guid Id, string Name)>, string>> PeopleAsync(CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<(Guid, string)>>(async (context, token) =>
            (await context.People.Where(person => person.Name != null && !person.Ignored).Select(person => new { person.Id, person.Name }).ToListAsync(token))
            .Select(person => (person.Id, person.Name!)).OrderBy(person => person.Item2, StringComparer.CurrentCultureIgnoreCase).ToList(), cancellationToken);

    /// <summary>The accounts that hold photos in the photo index, by name.</summary>
    /// <returns>The accounts; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<AccountOption>, string>> AccountsAsync(CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlyList<AccountOption>>(async (context, token) =>
            (await context.Photos.Select(photo => new { photo.AccountId, photo.AccountName }).Distinct().ToListAsync(token))
            .Select(account => new AccountOption(account.AccountId, account.AccountName)).OrderBy(account => account.Name, StringComparer.CurrentCultureIgnoreCase).ToList(), cancellationToken);

    /// <summary>A page of an album's photos, newest first.</summary>
    /// <returns>The photos; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<Photo>, string>> PhotosAsync(long albumId, int skip, int take, CancellationToken cancellationToken)
        => Task.Run(() => database.ReadAsync<IReadOnlyList<Photo>>(async (context, token) =>
        {
            var album = await context.Albums.AsNoTracking().SingleAsync(row => row.Id == albumId, token);

            return await Members(context, album).AsNoTracking().OrderByDescending(photo => photo.TimelineDate).ThenBy(photo => photo.ItemId).Skip(skip).Take(take).ToListAsync(token);
        }, cancellationToken), cancellationToken);

    /// <summary>Creates an album.</summary>
    /// <returns>Its id; or why it could not be saved.</returns>
    public Task<Result<long, string>> CreateAsync(string name, AlbumRules rules, IReadOnlyCollection<Guid> added, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var album = context.Albums.Add(new Album { Name = name.Trim(), Rules = JsonSerializer.Serialize(rules, Json) }).Entity;
            _ = await context.SaveChangesAsync(token);
            foreach (var itemId in added.Distinct()) _ = context.AlbumItems.Add(new AlbumItem { AlbumId = album.Id, ItemId = itemId });
            _ = await context.SaveChangesAsync(token);

            return album.Id;
        }, cancellationToken);

    /// <summary>Renames an album and replaces its rules; photos added or left out by hand stay so.</summary>
    /// <returns><see cref="Unit"/>; or why it could not be saved.</returns>
    public Task<Result<Unit, string>> UpdateAsync(long albumId, string name, AlbumRules rules, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            _ = await context.Albums.Where(album => album.Id == albumId).ExecuteUpdateAsync(
                setters => setters.SetProperty(album => album.Name, name.Trim()).SetProperty(album => album.Rules, JsonSerializer.Serialize(rules, Json)).SetProperty(album => album.CountStamp, (string?)null),
                token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>Deletes an album; its photos are untouched.</summary>
    /// <returns><see cref="Unit"/>; or why it could not be saved.</returns>
    public Task<Result<Unit, string>> DeleteAsync(long albumId, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            _ = await context.AlbumItems.Where(item => item.AlbumId == albumId).ExecuteDeleteAsync(token);
            _ = await context.Albums.Where(album => album.Id == albumId).ExecuteDeleteAsync(token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>Adds photos by hand, whatever the rules say, or with <paramref name="include"/> false leaves them out by hand.</summary>
    /// <returns><see cref="Unit"/>; or why it could not be saved.</returns>
    public Task<Result<Unit, string>> SetIncludedAsync(long albumId, IReadOnlyCollection<Guid> itemIds, bool include, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var existing = await context.AlbumItems.Where(item => item.AlbumId == albumId && itemIds.Contains(item.ItemId)).ToDictionaryAsync(item => item.ItemId, token);
            foreach (var itemId in itemIds.Distinct())
            {
                var item = existing.GetValueOrDefault(itemId) ?? context.AlbumItems.Add(new AlbumItem { AlbumId = albumId, ItemId = itemId }).Entity;
                item.Excluded = !include;
            }

            _ = await context.Albums.Where(album => album.Id == albumId).ExecuteUpdateAsync(setters => setters.SetProperty(album => album.CountStamp, (string?)null), token);
            _ = await context.SaveChangesAsync(token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>The photos an album holds: those its rules match plus those added by hand, less those left out by hand.</summary>
    /// <returns>The query, still to run.</returns>
    internal IQueryable<Photo> Members(PhotoIndexDbContext context, Album album)
    {
        var rules = Rules(album);
        var albumId = album.Id;
        var matched = rules.Any ? rules.Apply(context, context.Photos, DateOnly.FromDateTime(time.GetLocalNow().DateTime)) : context.Photos.Where(_ => false);
        var added = context.AlbumItems.Where(item => item.AlbumId == albumId && !item.Excluded).Select(item => item.ItemId);
        var excluded = context.AlbumItems.Where(item => item.AlbumId == albumId && item.Excluded).Select(item => item.ItemId);

        return context.Photos.Where(photo => (matched.Any(match => match.ItemId == photo.ItemId) || added.Contains(photo.ItemId)) && !excluded.Contains(photo.ItemId));
    }

    private static AlbumRules Rules(Album album) => JsonSerializer.Deserialize<AlbumRules>(album.Rules, Json) ?? new AlbumRules();

    // Changes when photos are listed, read or marked, so cached counts are counted again, as they are when the number of tags a rule looks at changes; a new day changes "on this day" albums.
    private async Task<string> StampAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        var photos = await context.Photos.CountAsync(cancellationToken);
        var listed = await context.Photos.MaxAsync(photo => (long?)photo.ListedInRun, cancellationToken) ?? 0;
        var processed = await context.Photos.CountAsync(photo => photo.MetadataState != ProcessingState.Pending && photo.FaceState != ProcessingState.Pending, cancellationToken);
        var marks = await context.PhotoMarks.CountAsync(cancellationToken);
        var named = await context.Faces.CountAsync(face => face.PersonId != null, cancellationToken);
        var events = await context.Events.SumAsync(photoEvent => photoEvent.Members, cancellationToken);

        return $"{photos}:{listed}:{processed}:{marks}:{named}:{events}:{DateOnly.FromDateTime(time.GetLocalNow().DateTime):yyyyMMdd}";
    }
}
