using AStarDev.CloudSync.IPC;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Classification.Engine;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.Daemon;
using Microsoft.Extensions.Logging.Abstractions;
using static AStarDev.PhotoAndFileManager.TestsUnit.Classification.ClassificationFixture;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification;

/// <summary>The photo index sync with classification after each page.</summary>
public sealed class IndexedFileClassificationShould : IDisposable
{
    private readonly ClassificationFixture fixture = new();
    private readonly FakeDaemon daemon = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private FakeImageLibrary Images => daemon.Images;

    [Fact]
    public async Task tag_new_files_of_every_kind_page_by_page()
    {
        await SeedAsync();
        _ = Images.Add("Holiday/beach.jpg");
        _ = Images.Add("Work/plan.txt", kind: FileKind.Other);
        _ = Images.Add("Work/other.jpg");
        Images.PageSize = 2;

        await SyncAsync();

        (await fixture.TagsAsync()).ShouldBe([Auto("Holiday/beach.jpg", "holiday"), Auto("Holiday/beach.jpg", "jpg"), Auto("Work/other.jpg", "jpg"), Auto("Work/plan.txt", "txt")]);
    }

    [Fact]
    public async Task tag_a_renamed_file_by_its_new_path_and_keep_its_user_tags()
    {
        await SeedAsync();
        var file = Images.Add("Work/beach.jpg");
        await SyncAsync();
        await TagAsync(file, "txt");

        Images.Put(file with { RelativePath = "Holiday/beach.jpg" });
        await SyncAsync();

        (await fixture.TagsAsync()).ShouldBe([Auto("Holiday/beach.jpg", "holiday"), Auto("Holiday/beach.jpg", "jpg"), ("Holiday/beach.jpg", "txt", TagOrigin.User)]);
    }

    [Fact]
    public async Task keep_the_user_tags_of_a_photo_renamed_to_another_kind_of_file()
    {
        await SeedAsync();
        var file = Images.Add("Work/beach.jpg");
        await SyncAsync();
        await TagAsync(file, "holiday");

        Images.Put(file with { RelativePath = "Work/beach.txt", Kind = FileKind.Other });
        await SyncAsync();

        (await fixture.TagsAsync()).ShouldBe([("Work/beach.txt", "holiday", TagOrigin.User), Auto("Work/beach.txt", "txt")]);
    }

    [Fact]
    public async Task drop_the_tags_of_a_removed_file()
    {
        await SeedAsync();
        var file = Images.Add("Work/beach.jpg");
        await SyncAsync();
        await TagAsync(file, "holiday");

        Images.Remove(file.ItemId);
        await SyncAsync();

        (await fixture.TagsAsync()).ShouldBeEmpty();
        Ok(await fixture.Store.FileCountsAsync(Token)).ShouldBeEmpty();
    }

    [Fact]
    public async Task finish_the_index_run_when_tags_cannot_be_stored_and_try_the_file_again_on_the_next()
    {
        await SeedAsync();
        _ = Images.Add("Work/beach.jpg");
        await fixture.RefuseTagsAsync();

        await SyncAsync();
        (await fixture.TagsAsync()).ShouldBeEmpty();
        await fixture.AllowTagsAsync();
        await SyncAsync();

        (await fixture.TagsAsync()).ShouldBe([Auto("Work/beach.jpg", "jpg")]);
    }

    [Fact]
    public async Task finish_the_index_run_when_the_vocabulary_cannot_be_loaded_and_try_the_file_again_on_the_next()
    {
        await SeedAsync();
        _ = Images.Add("Work/beach.jpg");
        await fixture.ExecuteAsync("ALTER TABLE Categories RENAME TO Hidden");

        await SyncAsync();
        await fixture.ExecuteAsync("ALTER TABLE Hidden RENAME TO Categories");
        await SyncAsync();

        (await fixture.TagsAsync()).ShouldBe([Auto("Work/beach.jpg", "jpg")]);
    }

    [Fact]
    public async Task classify_a_page_again_when_a_term_is_added_meanwhile()
    {
        await SeedAsync();
        _ = await fixture.AddFilesAsync("Work/beach.jpg");
        var place = Ok(await fixture.Store.CategoriesAsync(Token)).Single(category => category.Name == "Place");
        var classifier = new FileClassifier([new DictionaryTermSignal(), new FirstCallSignal(() => fixture.AddTermAsync("beach", place.Id).GetAwaiter().GetResult())]);

        await new PendingFileClassifier(fixture.Store, fixture.Vocabulary, classifier, NullLogger<PendingFileClassifier>.Instance, fixture.Ready).RunAsync(Token);

        (await fixture.TagsAsync()).ShouldBe([Auto("Work/beach.jpg", "beach")]);
    }

    [Fact]
    public async Task leave_files_pending_until_the_terms_are_copied()
    {
        await SeedAsync();
        _ = Images.Add("Work/beach.jpg");

        await SyncAsync(new ClassificationReady());

        (await fixture.TagsAsync()).ShouldBeEmpty();
        Ok(await fixture.Store.PendingFilesAsync(10, Token)).Select(file => file.Path).ShouldBe(["Work/beach.jpg"]);
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await SeedAsync();
        _ = await fixture.AddFilesAsync("Work/beach.jpg");

        _ = await Should.ThrowAsync<OperationCanceledException>(() => fixture.Pending.RunAsync(new CancellationToken(true)));

        (await fixture.TagsAsync()).ShouldBeEmpty();
    }

    public void Dispose() => fixture.Dispose();

    private static (string Path, string Term, TagOrigin Origin) Auto(string path, string term) => (path, term, TagOrigin.Automatic);

    private Task SeedAsync() => fixture.SeedAsync(("jpg", "Colour"), ("txt", "Colour"), ("holiday", "Place"));

    private async Task TagAsync(ImageFileView file, string text)
    {
        var term = Ok(await fixture.Store.TermsAsync(Token)).Single(candidate => candidate.Text == text);
        _ = Ok(await fixture.Store.AddUserTagAsync(file.ItemId, term.Id, Token));
    }

    private async Task SyncAsync(ClassificationReady? ready = null)
    {
        var classifier = new PendingFileClassifier(fixture.Store, fixture.Vocabulary, Classifier, NullLogger<PendingFileClassifier>.Instance, ready ?? fixture.Ready);
        using var sync = new PhotoIndexSync(fixture.Database, () => daemon, PhotoIndexSync.DefaultInterval, TimeProvider.System, NullLogger<PhotoIndexSync>.Instance, classifier);

        (await sync.RunAsync(Token)).State.ShouldBe(PhotoIndexState.UpToDate);
    }

    /// <summary>Finds nothing, and runs an action the first time it is asked.</summary>
    private sealed class FirstCallSignal(Action onFirstCall) : IClassificationSignal
    {
        private bool called;

        public IReadOnlyList<ClassificationCandidate> Evaluate(string path, ClassificationVocabulary vocabulary)
        {
            if (!called) onFirstCall();
            called = true;

            return [];
        }
    }
}
