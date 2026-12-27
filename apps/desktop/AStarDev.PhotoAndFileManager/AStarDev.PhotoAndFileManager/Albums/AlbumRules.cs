using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Albums;

/// <summary>
/// What a smart album holds: every rule given must match (AND); a rule left empty matches every photo. No rule at all means only the photos added by hand.
/// </summary>
/// <param name="From">Taken on or after this day.</param>
/// <param name="To">Taken on or before this day.</param>
/// <param name="OnThisDay">Taken on today's day and month, in any year.</param>
/// <param name="Place">A town, region or country from the offline place names, whole and ignoring case.</param>
/// <param name="PersonId">A named person's face is in the photo.</param>
/// <param name="TermId">Tagged with this term, while it is active.</param>
/// <param name="Category">Tagged with an active term of this category, ignoring case.</param>
/// <param name="FavouritesOnly">Only starred photos.</param>
/// <param name="Camera">The camera make or model contains this text.</param>
/// <param name="AccountId">Held in this account.</param>
/// <param name="MinimumMegapixels">At least this many megapixels.</param>
/// <param name="NotClutter">Leave out screenshots and files on the clean-up removal list.</param>
/// <param name="EventId">In this event.</param>
/// <param name="TripId">In this trip.</param>
/// <param name="Text">The file name or folder contains this text, as in a saved search.</param>
internal sealed record AlbumRules(
    DateOnly? From = null,
    DateOnly? To = null,
    bool OnThisDay = false,
    string? Place = null,
    Guid? PersonId = null,
    Guid? TermId = null,
    string? Category = null,
    bool FavouritesOnly = false,
    string? Camera = null,
    Guid? AccountId = null,
    double? MinimumMegapixels = null,
    bool NotClutter = false,
    long? EventId = null,
    long? TripId = null,
    string? Text = null)
{
    /// <summary>Whether any rule is set; an album with none holds only the photos added by hand.</summary>
    public bool Any => this != new AlbumRules();

    /// <summary>Narrows <paramref name="photos"/> to those every rule matches.</summary>
    /// <param name="context">The photo index, for rules that look at faces, tags, marks and events.</param>
    /// <param name="photos">The photos to narrow.</param>
    /// <param name="today">Today, for <see cref="OnThisDay"/>.</param>
    /// <returns>The query, still to run.</returns>
    public IQueryable<Photo> Apply(PhotoIndexDbContext context, IQueryable<Photo> photos, DateOnly today)
    {
        if (From is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue);
            photos = photos.Where(photo => photo.TimelineDate >= start);
        }

        if (To is { } to)
        {
            var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue);
            photos = photos.Where(photo => photo.TimelineDate < end);
        }

        if (OnThisDay) photos = photos.Where(photo => photo.TimelineDate != null && photo.TimelineDate.Value.Month == today.Month && photo.TimelineDate.Value.Day == today.Day);
        if (Place is { Length: > 0 } place)
        {
            var lower = place.ToLowerInvariant();
            photos = photos.Where(photo => (photo.Town != null && photo.Town.ToLower() == lower) || (photo.Region != null && photo.Region.ToLower() == lower)
                || (photo.Country != null && photo.Country.ToLower() == lower));
        }

        if (PersonId is { } person) photos = photos.Where(photo => context.Faces.Any(face => face.ItemId == photo.ItemId && face.PersonId == person));
        // Lists the tagged files once; looking up every photo's tags instead took minutes for a category in half a million files.
        if (TermId is { } term)
        {
            var tagged = WithTerm(context, term);
            photos = photos.Where(photo => tagged.Contains(photo.ItemId));
        }

        if (Category is { Length: > 0 } category)
        {
            var tagged = InCategory(context, category);
            photos = photos.Where(photo => tagged.Contains(photo.ItemId));
        }

        if (FavouritesOnly) photos = photos.Where(photo => context.PhotoMarks.Any(mark => mark.ItemId == photo.ItemId && mark.Favourite));
        if (Camera is { Length: > 0 } camera)
        {
            var lower = camera.ToLowerInvariant();
            photos = photos.Where(photo => (photo.CameraMake != null && photo.CameraMake.ToLower().Contains(lower)) || (photo.CameraModel != null && photo.CameraModel.ToLower().Contains(lower)));
        }

        if (AccountId is { } account) photos = photos.Where(photo => photo.AccountId == account);
        if (MinimumMegapixels is { } megapixels)
        {
            var pixels = (long)Math.Ceiling(megapixels * 1_000_000);
            photos = photos.Where(photo => photo.Width != null && photo.Height != null && (long)photo.Width.Value * photo.Height.Value >= pixels);
        }

        if (NotClutter)
        {
            photos = photos.Where(photo => photo.ScreenshotRule == null && !context.PhotoMarks.Any(mark => mark.ItemId == photo.ItemId && mark.OnCleanupList));
        }

        if (EventId is { } eventId) photos = photos.Where(photo => photo.EventId == eventId);
        if (TripId is { } tripId) photos = photos.Where(photo => context.Events.Any(photoEvent => photoEvent.Id == photo.EventId && photoEvent.TripId == tripId));
        if (Text is { Length: > 0 } text)
        {
            var lower = text.ToLowerInvariant();
            photos = photos.Where(photo => photo.RelativePath.ToLower().Contains(lower));
        }

        return photos;
    }

    /// <summary>How many tags the term and category rules look at, which tells cheaply whether they may match other photos than before.</summary>
    /// <param name="context">The photo index.</param>
    /// <returns>The number of tags; 0 without such a rule.</returns>
    public async Task<int> TagCountAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
        => (TermId is { } term ? await WithTerm(context, term).CountAsync(cancellationToken) : 0)
            + (Category is { Length: > 0 } category ? await InCategory(context, category).CountAsync(cancellationToken) : 0);

    private static IQueryable<Guid> WithTerm(PhotoIndexDbContext context, Guid termId)
        => context.FileTags.Where(tag => tag.TermId == termId && context.Terms.Any(term => term.Id == termId && term.Status == TermStatus.Active)).Select(tag => tag.ItemId);

    private static IQueryable<Guid> InCategory(PhotoIndexDbContext context, string name)
        => from category in context.Categories
           join term in context.Terms on category.Id equals term.CategoryId
           join tag in context.FileTags on term.Id equals tag.TermId
           where category.Name == name && term.Status == TermStatus.Active
           select tag.ItemId;
}
