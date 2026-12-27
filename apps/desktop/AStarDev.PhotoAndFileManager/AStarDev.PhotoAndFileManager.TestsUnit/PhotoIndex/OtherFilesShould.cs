using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Ai;
using AStarDev.PhotoAndFileManager.Albums;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Cleanup;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.Events;
using AStarDev.PhotoAndFileManager.Map;
using AStarDev.PhotoAndFileManager.Memories;
using AStarDev.PhotoAndFileManager.People;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Places;
using AStarDev.PhotoAndFileManager.Storage;
using AStarDev.PhotoAndFileManager.Tags;
using AStarDev.PhotoAndFileManager.TestsUnit.Wallpaper;
using AStarDev.PhotoAndFileManager.Timeline;
using AStarDev.PhotoAndFileManager.Wallpaper;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

/// <summary>
/// Gives two files everything the photo screens and workers look for, then runs them all.
/// The same files are found everywhere as photos, which proves each check looks at them, and as other files only among the exact copies.
/// </summary>
public sealed class OtherFilesShould : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

    // Exact copies of any kind of file are found and their space counted; no other check covers other files.
    private static readonly string[] EveryFileChecks = ["exact totals", "exact not hashed", "exact page", "storage savings"];

    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly FakeTimeProvider time = new(Now);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task stay_out_of_every_photo_screen_and_worker_but_be_found_as_exact_copies()
        => (await FoundAsync(FileKind.Other)).Where(check => check.Value != 0).Select(check => check.Key).ShouldBe(EveryFileChecks);

    [Fact]
    public async Task be_found_by_every_check_when_they_are_photos()
        => (await FoundAsync(FileKind.Image)).Where(check => check.Value == 0).ShouldBeEmpty();

    [Fact]
    public async Task leave_the_similar_photos_when_a_photo_becomes_another_kind_of_file()
    {
        var database = await temporary.MigratedAsync();
        await SeedAsync(database, FileKind.Image);
        var similar = new SimilarPhotos(database);
        _ = Value(await similar.RefreshAsync(Token));
        await using var context = database.CreateContext();
        var renamed = await context.Photos.OrderBy(photo => photo.RelativePath).Select(photo => photo.ItemId).FirstAsync(Token);
        (await context.SimilarPairs.AnyAsync(pair => pair.FirstItemId == renamed || pair.SecondItemId == renamed, Token)).ShouldBeTrue();
        _ = await context.Photos.Where(photo => photo.ItemId == renamed).ExecuteUpdateAsync(setters => setters.SetProperty(photo => photo.Kind, FileKind.Other), Token);

        _ = Value(await similar.RefreshAsync(Token));

        (await context.SimilarPairs.AnyAsync(pair => pair.FirstItemId == renamed || pair.SecondItemId == renamed, Token)).ShouldBeFalse();
        (await context.SimilarPairs.CountAsync(Token)).ShouldBe(2);
    }

    public void Dispose() => temporary.Dispose();

    private static T Value<T>(Result<T, string> result) => result.ShouldBeOfType<Ok<T, string>>().Value;

    private async Task<Dictionary<string, long>> FoundAsync(FileKind kind)
    {
        var database = await temporary.MigratedAsync();
        await SeedAsync(database, kind);
        Dictionary<string, long> found = [];
        var stage = new EveryPhotoWorker(database);
        _ = await stage.RunAsync(Token);
        found["photo stage workers"] = stage.Processed;

        var similar = new SimilarPhotos(database);
        var refresh = Value(await similar.RefreshAsync(Token));
        (found["similar refresh"], found["similar matches"]) = (refresh.Checked, refresh.Pairs);
        found["similar sets"] = Value(await similar.TotalsAsync(SimilarKind.Similar, Token)).Sets;
        var exact = new ExactDuplicates(database);
        var totals = Value(await exact.TotalsAsync(Token));
        (found["exact totals"], found["exact not hashed"]) = (totals.Sets, totals.NotHashed);
        found["exact page"] = Value(await exact.PageAsync(null, 10, Token)).Sum(set => set.Photos.Count);

        var screenshots = new ScreenshotFinder(database, new TagSettings(database), stage, time, NullLogger<ScreenshotFinder>.Instance);
        found["screenshots"] = Value(await screenshots.RunAsync(Token)).Found;
        var cleanup = new CleanupReview(database);
        found["clean-up"] = Value(await cleanup.TotalsAsync(CleanupKind.Screenshots, CleanupThresholds.Default, Token)).Files;
        found["storage savings"] = Value(await new StorageSavings(new DuplicateReview(database, exact, similar), cleanup).CalculateAsync(CleanupThresholds.Default, Token)).Count;

        var timeline = new PhotoTimeline(database, time);
        found["timeline buckets"] = Value(await timeline.BucketsAsync(TimelineLevel.Month, new TimelineFilter(), Token)).Sum(bucket => bucket.Count);
        found["timeline page"] = Value(await timeline.PageAsync(new TimelineRange(), null, 10, new TimelineFilter(), Token)).Count;
        found["undated"] = Value(await timeline.UndatedCountAsync(new TimelineFilter(), Token));
        found["place filter"] = Value(await timeline.PlacesAsync(Token)).Count;
        found["map"] = Value(await new PhotoMap(database).PointsAsync(new TimelineRange(), new TimelineFilter(), Token)).Count;

        var events = await new EventFinder(database, EventRules.Default, TripRules.Default, stage, time, NullLogger<EventFinder>.Instance).RunAsync(Token);
        found["event finder"] = Value(events).Match(run => run.Grouped, () => 0);
        found["events"] = Value(await new EventStore(database).ListAsync(new MomentFilter(), Token)).Count;
        found["people"] = Value(await new PeopleStore(database).PeopleAsync(Token)).Sum(person => person.Faces);

        var albums = new AlbumStore(database, time);
        _ = Value(await albums.CreateAsync("Favourites", new AlbumRules(FavouritesOnly: true), [], Token));
        found["albums"] = Value(await albums.ListAsync(Token)).Sum(album => album.Count);
        var picker = new MemoryPicker(database, time, new Random(7));
        found["memories"] = Value(await picker.TodayAsync(10, 0, Token)).Sum(group => group.Photos.Count);
        var wallpaper = new WallpaperChanger(database, picker, new FakeProcessRunner(), time, "KDE", NullLogger<WallpaperChanger>.Instance);
        found["wallpaper folders"] = Value(await wallpaper.PhotoFoldersAsync(Token)).Count;

        found["place tags"] = await TaggedAsync(new PlaceTagSender(database, temporary.Classification, new ClassificationReady(), TimeSpan.FromMinutes(5), time, NullLogger<PlaceTagSender>.Instance).RunAsync(Token));
        found["person tags"] = await TaggedAsync(new PersonTagSender(database, temporary.Classification, new ClassificationReady(), TimeSpan.FromMinutes(5), time, NullLogger<PersonTagSender>.Instance).RunAsync(Token));
        found["AI tags"] = await TaggedAsync(new PhotoTagger(database, temporary.Classification, new ClassificationReady(), LoadText, new TagSettings(database), TimeSpan.FromMinutes(5), time, NullLogger<PhotoTagger>.Instance).RunAsync(Token));

        return found;
    }

    private async Task<int> TaggedAsync(Task run)
    {
        await run;
        var tagged = await temporary.TagsAsync();
        await temporary.RemoveTagsAsync();

        return tagged.Count;
    }

    private static Task<Result<Func<string, float[]>, string>> LoadText(CancellationToken cancellationToken)
        => Task.FromResult<Result<Func<string, float[]>, string>>(new Ok<Func<string, float[]>, string>(prompt => prompt == "a photo of a beach" ? [1, 0] : [0, 1]));

    private static async Task SeedAsync(PhotoDatabase database, FileKind kind)
    {
        await using var context = database.CreateContext();
        var account = Guid.NewGuid();
        var person = context.People.Add(new Person { Id = Guid.NewGuid(), Name = "Ada" }).Entity;
        // Two alike and dated, one without a date, one not hashed yet.
        for (var number = 1; number <= 4; number++)
        {
            var name = $"Pictures/Screenshot_{number}.png";
            var file = new Photo
            {
                ItemId = Guid.NewGuid(), AccountId = account, AccountName = "Ada", RelativePath = name, LocalPath = "/photos/" + name, Size = 1000, LocalHash = number == 4 ? null : "hash-1",
                ModifiedUtc = Now, FirstSeenUtc = Now, Kind = kind, MetadataState = ProcessingState.Done, PerceptualHashState = ProcessingState.Done, PHash = 42, ClipState = ProcessingState.Done,
                ClipVersion = ClipEmbeddingWorker.Version, FaceState = ProcessingState.Done, QualityState = ProcessingState.Done, Width = 4000, Height = 3000, Latitude = 36.7, Longitude = -4.4,
                Town = "Málaga", Country = "Spain", DateTaken = number == 3 ? null : new DateTime(2025, 6, 15, 10, number, 0), DateTakenEstimated = false
            };
            _ = context.Photos.Add(file);
            _ = context.PhotoMarks.Add(new PhotoMark { ItemId = file.ItemId, Favourite = true });
            _ = context.PhotoEmbeddings.Add(new PhotoEmbedding { ItemId = file.ItemId, Vector = Embedding.ToBytes([1, 0]) });
            _ = context.Faces.Add(new PhotoFace { Id = Guid.NewGuid(), ItemId = file.ItemId, PersonId = person.Id, Embedding = Embedding.ToBytes([1, 0]), Grouped = true });
        }

        _ = await context.SaveChangesAsync(Token);
    }

    /// <summary>A stage that wants every file, through the queue all the photo stage workers share.</summary>
    private sealed class EveryPhotoWorker(PhotoDatabase database) : PhotoStageWorker(database, 1, TimeProvider.System, photo => !photo.PairsFound && photo.CameraModel == null)
    {
        private int processed;

        public int Processed => processed;

        protected override Func<Photo, PhotoIndexDbContext, bool> Process(Photo photo)
        {
            _ = Interlocked.Increment(ref processed);

            return (row, _) =>
            {
                row.CameraModel = "Read";

                return true;
            };
        }

        protected override void LogBatch(int done, int notDone)
        {
        }

        protected override void LogFailure(string reason)
        {
        }
    }
}
