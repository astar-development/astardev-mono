using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.Tags;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Avalonia;
using Avalonia.Media;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Tags;

public sealed class TagReviewViewModelShould : IDisposable
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);
    private static readonly DateTimeOffset Modified = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly string thumbs = Path.Combine(Path.GetTempPath(), $"thumbs-{Guid.NewGuid():N}");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_unreviewed_tags_that_reach_the_threshold_lowest_score_first()
    {
        var photo = await SeedAsync(("beach", 0.9f, null), ("dog", 0.62f, null), ("snow", 0.4f, null), ("city", 0.7f, TagReview.Accepted));
        var review = ViewModel();

        await review.RefreshCommand.ExecuteAsync(null);

        review.Items.Select(item => (item.Label, item.ScoreText)).ShouldBe([("dog (Scene)", "62%"), ("beach (Scene)", "90%")]);
        review.Items.ShouldAllBe(item => item.Tile.ItemId == photo);
        review.Items[0].Tile.ShouldBeSameAs(review.Items[1].Tile);
    }

    [Fact]
    public async Task keep_the_users_review_and_take_the_tag_off_the_list()
    {
        _ = await SeedAsync(("beach", 0.9f, null), ("dog", 0.62f, null));
        var review = ViewModel();
        await review.RefreshCommand.ExecuteAsync(null);

        await review.RejectCommand.ExecuteAsync(review.Items[0]);
        await review.AcceptCommand.ExecuteAsync(review.Items[0]);

        review.Items.ShouldBeEmpty();
        review.MessageText.ShouldBeEmpty();
        await using var context = temporary.Database.CreateContext();
        (await context.PhotoTags.OrderBy(tag => tag.Term).Select(tag => tag.Review).ToListAsync(Token)).ShouldBe([TagReview.Accepted, TagReview.Rejected]);
    }

    [Fact]
    public async Task say_when_nothing_waits_for_review()
    {
        _ = await temporary.MigratedAsync();
        var review = ViewModel();

        await review.RefreshCommand.ExecuteAsync(null);

        review.MessageText.ShouldBe("No tags are waiting for review.");
    }

    public void Dispose()
    {
        temporary.Dispose();
        if (Directory.Exists(thumbs)) Directory.Delete(thumbs, true);
    }

    private TagReviewViewModel ViewModel()
        => new(temporary.Database, new TagSettings(temporary.Database), new PhotoMarkStore(temporary.Database), new ThumbnailCache(thumbs, long.MaxValue, TimeProvider.System), new NoFolders(),
            English, CultureInfo.GetCultureInfo("en-GB"), _ => new FakeImage(), action => action());

    private async Task<Guid> SeedAsync(params (string Term, float Score, TagReview? Review)[] tags)
    {
        var database = await temporary.MigratedAsync();
        await using var context = database.CreateContext();
        var photo = new Photo { ItemId = Guid.NewGuid(), RelativePath = "Pictures/1.jpg", LocalPath = "/photos/1.jpg", ModifiedUtc = Modified, FirstSeenUtc = Modified };
        _ = context.Photos.Add(photo);
        context.PhotoTags.AddRange(tags.Select(tag => new PhotoTag { ItemId = photo.ItemId, Category = "Scene", Term = tag.Term, Score = tag.Score, Review = tag.Review }));
        _ = await context.SaveChangesAsync(Token);

        return photo.ItemId;
    }

    private sealed class NoFolders : IFolderOpener
    {
        public Result<Unit, string> Open(string folder) => Unit.Instance;
    }

    private sealed class FakeImage : IImage
    {
        public Size Size => new(1, 1);

        public void Draw(DrawingContext context, Rect sourceRect, Rect destRect)
        {
        }
    }
}
