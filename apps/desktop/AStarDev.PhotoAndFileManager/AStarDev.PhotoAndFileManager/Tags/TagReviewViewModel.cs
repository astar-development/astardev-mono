using System.Collections.ObjectModel;
using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Tags;

/// <summary>One AI tag waiting for review: the photo, the term and its category, and the score.</summary>
/// <param name="Tile">The photo.</param>
/// <param name="Category">The category.</param>
/// <param name="Term">The term.</param>
/// <param name="Label">The term and its category, such as "beach (Scene)".</param>
/// <param name="ScoreText">The confidence, such as "62%".</param>
internal sealed record TagReviewItem(PhotoTile Tile, string Category, string Term, string Label, string ScoreText);

/// <summary>
/// The AI tag review: the tags that reach the threshold and nobody has reviewed, lowest score first, so the doubtful ones come first.
/// Accepting keeps a tag whatever its score; rejecting means it is never put on the photo, or the tagger takes it off at its next run.
/// </summary>
/// <param name="database">The photo index.</param>
/// <param name="settings">The threshold.</param>
/// <param name="marks">Stores the favourites and the photos never to be shown.</param>
/// <param name="thumbnails">Makes and keeps the thumbnails.</param>
/// <param name="folders">Opens the folder that holds a photo.</param>
/// <param name="localisation">The texts.</param>
/// <param name="culture">Formats the scores.</param>
/// <param name="images">Turns encoded image bytes into an image the view can draw.</param>
/// <param name="post">Runs an action on the UI thread.</param>
internal sealed partial class TagReviewViewModel(
    PhotoDatabase database,
    TagSettings settings,
    PhotoMarkStore marks,
    ThumbnailCache thumbnails,
    IFolderOpener folders,
    LocalisationService localisation,
    CultureInfo culture,
    Func<Stream, IImage> images,
    Action<Action> post) : PhotoListViewModel(marks, thumbnails, folders, localisation, culture, images, post)
{
    /// <summary>How many tags one page loads.</summary>
    public const int PageSize = 60;

    private readonly List<PhotoTile> tiles = [];

    /// <summary>The tags waiting for review, lowest score first.</summary>
    public ObservableCollection<TagReviewItem> Items { get; } = [];

    /// <summary>Whether more tags may follow the last one loaded.</summary>
    [ObservableProperty]
    public partial bool HasMore { get; private set; }

    /// <inheritdoc/>
    protected override IList<PhotoTile> ViewerPhotos => tiles;

    /// <summary>Loads the first page of tags waiting for review.</summary>
    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        Items.Clear();
        tiles.Clear();
        await LoadPageAsync(cancellationToken);
    }

    /// <summary>Loads the next page of tags.</summary>
    [RelayCommand]
    private Task LoadMoreAsync(CancellationToken cancellationToken) => HasMore ? LoadPageAsync(cancellationToken) : Task.CompletedTask;

    [RelayCommand]
    private Task AcceptAsync(TagReviewItem item, CancellationToken cancellationToken) => ReviewAsync(item, TagReview.Accepted, cancellationToken);

    [RelayCommand]
    private Task RejectAsync(TagReviewItem item, CancellationToken cancellationToken) => ReviewAsync(item, TagReview.Rejected, cancellationToken);

    private async Task LoadPageAsync(CancellationToken cancellationToken)
    {
        var threshold = await settings.ThresholdAsync(cancellationToken);
        var skip = Items.Count;
        var page = await database.ReadAsync((context, token) => context.PhotoTags.AsNoTracking()
            .Where(tag => tag.Review == null && tag.Score > 0 && tag.Score >= threshold)
            .OrderBy(tag => tag.Score).ThenBy(tag => tag.ItemId).ThenBy(tag => tag.Category).ThenBy(tag => tag.Term)
            .Skip(skip).Take(PageSize + 1)
            .Join(context.Photos.AsNoTracking(), tag => tag.ItemId, photo => photo.ItemId, (tag, photo) => new { Tag = tag, Photo = photo })
            .ToListAsync(token), cancellationToken);
        _ = page.Tap(
            rows =>
            {
                HasMore = rows.Count > PageSize;
                foreach (var row in rows.Take(PageSize))
                {
                    var tile = tiles.FirstOrDefault(tile => tile.ItemId == row.Photo.ItemId) ?? new PhotoTile(row.Photo);
                    if (!tiles.Contains(tile)) tiles.Add(tile);
                    Items.Add(new TagReviewItem(tile, row.Tag.Category, row.Tag.Term, $"{row.Tag.Term} ({row.Tag.Category})", row.Tag.Score.ToString("P0", Culture)));
                }

                MessageText = Items.Count == 0 ? Localisation.Get(PhotoManagerText.TagReviewEmpty) : string.Empty;
            },
            reason => MessageText = Localisation.Format(PhotoManagerText.TagReviewFailed, ("reason", reason)));
    }

    private async Task ReviewAsync(TagReviewItem item, TagReview review, CancellationToken cancellationToken)
    {
        var saved = await database.ReadAsync(async (context, token) =>
        {
            var tag = await context.PhotoTags.SingleAsync(row => row.ItemId == item.Tile.ItemId && row.Category == item.Category && row.Term == item.Term, token);
            tag.Review = review;
            _ = await context.Photos.Where(photo => photo.ItemId == item.Tile.ItemId).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.ScreenshotChecked, false), token);
            _ = await context.SaveChangesAsync(token);

            return Unit.Instance;
        }, cancellationToken);
        _ = saved.Tap(_ => Items.Remove(item), reason => MessageText = Localisation.Format(PhotoManagerText.TagReviewFailed, ("reason", reason)));
    }
}
