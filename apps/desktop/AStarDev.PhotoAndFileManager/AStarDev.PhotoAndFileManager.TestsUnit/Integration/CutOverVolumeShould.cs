using System.Diagnostics;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Classification.Copying;
using AStarDev.PhotoAndFileManager.Classification.Engine;
using AStarDev.PhotoAndFileManager.Classification.Seeding;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Integration;

/// <summary>Takes over from a CloudSync the size of a large library, over a real socket: 500,000 files and 1 million user tags.</summary>
[Collection(LargePhotoIndexCollection.Name)]
[Trait("Speed", "Slow")]
public sealed class CutOverVolumeShould : IDisposable
{
    private const int Files = 500_000;
    private const int TagsPerFile = 2;
    private const int Terms = 1_000;
    private const int TagsPerPage = 8_000;

    private readonly TemporaryPhotoDatabase temporary = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task store_every_term_and_tag_cloudsync_sends_and_classify_every_file()
    {
        var socket = Path.Combine(Path.GetTempPath(), $"cut-over-{Guid.NewGuid():N}.sock");
        await using var server = UnixSocketIpc.CreateServer(socket, _ => { }, NullLogger.Instance);
        server.MapQuery<GetDaemonStatus, DaemonStatusView>((_, _) => Answer(new DaemonStatusView(DaemonState.Running, "test", DateTimeOffset.UnixEpoch)));
        server.MapQuery<GetClassificationTerms, ClassificationTermsView>((query, _) => Answer(Page(query)));
        server.MapQuery<ListUserFileTags, UserFileTagsView>((query, _) => Answer(Page(query)));
        _ = (await server.StartAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();

        var store = new ClassificationStore(temporary.Database);
        using var vocabulary = new ClassificationVocabularyProvider(store);
        var classifier = new FileClassifier([new ExtensionSignal(), new FolderSegmentSignal(), new DictionaryTermSignal()]);
        using var reclassifier = new Reclassifier(store, vocabulary, classifier, TimeProvider.System, NullLogger<Reclassifier>.Instance);
        var copy = new ClassificationCopy(() => UnixSocketIpc.CreateClient(socket), temporary.Database, NullLogger<ClassificationCopy>.Instance);

        var watch = Stopwatch.StartNew();
        await using (var files = (await temporary.MigratedAsync()).CreateContext())
        {
            await IndexFileSearchVolumeShould.SeedFilesAsync(files);
            _ = files.SyncState.Add(new PhotoIndexSyncState { ChangeCursor = 1 });
            _ = await files.SaveChangesAsync(Token);
        }

        Report("files added", watch);
        (await copy.RunAsync(Token)).ShouldBeTrue(copy.Status.ToString());
        Report($"copied ({copy.Status.TermsStored} of {copy.Status.TermsSent} terms, {copy.Status.TagsStored} of {copy.Status.TagsSent} tags)", watch);
        (await new ClassificationSeeder(store, ClassificationSeed.Shipped, NullLogger<ClassificationSeeder>.Instance).SeedAsync(Token)).ShouldBeTrue();
        Report("seeded", watch);
        (await reclassifier.RunIfNeededAsync(Token)).ShouldBe(ReclassifyOutcome.Completed);
        Report("classified", watch);

        copy.Status.State.ShouldBe(CopyState.Complete);
        (copy.Status.TagsSent, copy.Status.TagsStored).ShouldBe((Files * TagsPerFile, Files * TagsPerFile));
        copy.Status.TermsStored.ShouldBe(copy.Status.TermsSent);
        await using var context = temporary.Database.CreateContext();
        var tags = await context.FileTags.GroupBy(tag => tag.Origin).Select(group => new { group.Key, Count = group.Count() }).ToDictionaryAsync(row => row.Key, row => row.Count, Token);
        tags[TagOrigin.User].ShouldBe(Files * TagsPerFile);
        tags[TagOrigin.Automatic].ShouldBeGreaterThanOrEqualTo(Files);
        (await store.PendingFilesAsync(1, Token)).ShouldBeOfType<Ok<IReadOnlyList<ClassifiableFile>, ClassificationError>>().Value.ShouldBeEmpty();
    }

    public void Dispose() => temporary.Dispose();

    private static void Report(string what, Stopwatch watch)
    {
        TestContext.Current.TestOutputHelper?.WriteLine($"{what} in {watch.Elapsed.TotalSeconds:F1} s");
        watch.Restart();
    }

    private static Task<Result<T, IpcError>> Answer<T>(T answer) => Task.FromResult<Result<T, IpcError>>(new Ok<T, IpcError>(answer));

    // Numbered so that id order is number order. Terms start at 1, because an empty id would read as none.
    private static Guid Id(int number) => Guid.Parse($"{number:X8}-0000-4000-8000-000000000000");

    private static int Number(Guid id) => Convert.ToInt32(id.ToString()[..8], 16);

    private static ClassificationTermsView Page(GetClassificationTerms query)
        => new([.. Enumerable.Range(1, 10).Select(number => new ClassificationCategoryView(Id(number), $"Category {number}"))],
            [.. Enumerable.Range(1, Terms).Skip(query.Skip).Take(query.Take).Select(number => new ClassificationTermView(Id(number), $"term {number}", Id((number % 10) + 1), "User", false))], Terms);

    private static UserFileTagsView Page(ListUserFileTags query)
    {
        var first = query.After is { } after ? Number(after.ItemId) + 1 : 0;
        var take = Math.Min(query.Take, TagsPerPage) / TagsPerFile;
        var count = Math.Min(take, Files - first);

        return new UserFileTagsView([.. Enumerable.Range(first, count).SelectMany(file => Enumerable.Range(0, TagsPerFile).Select(tag => new UserFileTagView(Id(file), Id((file % (Terms / TagsPerFile)) + 1 + (tag * Terms / TagsPerFile)))))],
            first + count < Files, query.After is null ? Files * TagsPerFile : null);
    }
}
