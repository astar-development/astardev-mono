using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>
/// Stores and reads the user's favourites and "never show" photos in the photo index, keyed by CloudSync's item id (see <see cref="PhotoMark"/>).
/// The photo grid writes them; the memory and wallpaper pickers read them.
/// </summary>
/// <param name="database">The photo index.</param>
internal sealed class PhotoMarkStore(PhotoDatabase database)
{
    /// <summary>Stars or unstars a photo.</summary>
    /// <param name="itemId">CloudSync's item id of the photo.</param>
    /// <param name="favourite">Whether the photo is a favourite.</param>
    /// <returns><see cref="Unit"/>; or why it could not be stored.</returns>
    public Task<Result<Unit, string>> SetFavouriteAsync(Guid itemId, bool favourite, CancellationToken cancellationToken)
        => SaveAsync(itemId, mark => mark.Favourite = favourite, cancellationToken);

    /// <summary>Marks a photo never to be shown as wallpaper or in memories, or clears that.</summary>
    /// <param name="itemId">CloudSync's item id of the photo.</param>
    /// <param name="neverShow">Whether the photo must never be shown.</param>
    /// <returns><see cref="Unit"/>; or why it could not be stored.</returns>
    public Task<Result<Unit, string>> SetNeverShowAsync(Guid itemId, bool neverShow, CancellationToken cancellationToken)
        => SaveAsync(itemId, mark => mark.NeverShow = neverShow, cancellationToken);

    /// <summary>Reads the item ids of every favourite.</summary>
    /// <returns>The item ids; or why they could not be read.</returns>
    public Task<Result<IReadOnlySet<Guid>, string>> FavouritesAsync(CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlySet<Guid>>(async (context, token) => (await context.PhotoMarks.Where(mark => mark.Favourite).Select(mark => mark.ItemId).ToListAsync(token)).ToHashSet(), cancellationToken);

    /// <summary>Reads the item ids of every photo never to be shown as wallpaper or in memories.</summary>
    /// <returns>The item ids; or why they could not be read.</returns>
    public Task<Result<IReadOnlySet<Guid>, string>> NeverShownAsync(CancellationToken cancellationToken)
        => database.ReadAsync<IReadOnlySet<Guid>>(async (context, token) => (await context.PhotoMarks.Where(mark => mark.NeverShow).Select(mark => mark.ItemId).ToListAsync(token)).ToHashSet(), cancellationToken);

    private Task<Result<Unit, string>> SaveAsync(Guid itemId, Action<PhotoMark> change, CancellationToken cancellationToken)
        => database.ReadAsync(async (context, token) =>
        {
            var mark = await context.PhotoMarks.SingleOrDefaultAsync(row => row.ItemId == itemId, token) ?? context.PhotoMarks.Add(new PhotoMark { ItemId = itemId }).Entity;
            change(mark);
            if (mark is { Favourite: false, NeverShow: false, NotClutter: false, OnCleanupList: false }) _ = context.PhotoMarks.Remove(mark);
            _ = await context.SaveChangesAsync(token);

            return Unit.Instance;
        }, cancellationToken);
}
