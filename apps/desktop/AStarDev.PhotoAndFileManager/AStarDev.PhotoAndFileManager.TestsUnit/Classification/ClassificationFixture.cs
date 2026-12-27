using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Classification.Engine;
using AStarDev.PhotoAndFileManager.Classification.Seeding;
using AStarDev.PhotoAndFileManager.Classification.Suggestions;
using AStarDev.PhotoAndFileManager.Classification.Transfer;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification;

/// <summary>Classification over a photo index of its own, without a seed until one is applied.</summary>
internal sealed class ClassificationFixture : IDisposable
{
    private readonly TemporaryPhotoDatabase temporary = new();

    public ClassificationFixture()
    {
        Store = new ClassificationStore(temporary.Database);
        Vocabulary = new ClassificationVocabularyProvider(Store);
        Suggestions = new ClassificationSuggestions(Store);
        Transfer = new ClassificationTransfer(Store, Suggestions);
        Reclassifier = ReclassifierWith(2);
        Pending = new PendingFileClassifier(Store, Vocabulary, Classifier, NullLogger<PendingFileClassifier>.Instance, Ready);
        Ready.Set();
        Seeder = new ClassificationSeeder(Store, () => Seed, NullLogger<ClassificationSeeder>.Instance);
    }

    public static FileClassifier Classifier { get; } = new([new ExtensionSignal(), new FolderSegmentSignal(), new DictionaryTermSignal()]);

    public PhotoDatabase Database => temporary.Database;

    /// <summary>Set from the start, as after the copy from CloudSync.</summary>
    public ClassificationReady Ready { get; } = new();

    public ClassificationStore Store { get; }

    public ClassificationVocabularyProvider Vocabulary { get; }

    public ClassificationSuggestions Suggestions { get; }

    public ClassificationTransfer Transfer { get; }

    /// <summary>Works in batches of two files.</summary>
    public Reclassifier Reclassifier { get; }

    public PendingFileClassifier Pending { get; }

    public ClassificationSeeder Seeder { get; }

    /// <summary>The seed <see cref="Seeder"/> applies.</summary>
    public Result<ClassificationSeed, string> Seed { get; set; } = SeedOf("1");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static ClassificationSeed SeedOf(string version, params (string Text, string Category)[] terms)
        => new(version, ["Colour", "Place"], [.. terms.Select(term => new SeedTerm(term.Text, term.Category))]);

    public static T Ok<T>(Result<T, ClassificationError> result) => result.ShouldBeOfType<Ok<T, ClassificationError>>().Value;

    public static ClassificationFailure Refused<T>(Result<T, ClassificationError> result) => result.ShouldBeOfType<Fail<T, ClassificationError>>().Error.Reason;

    public Reclassifier ReclassifierWith(int batchSize) => new(Store, Vocabulary, Classifier, TimeProvider.System, NullLogger<Reclassifier>.Instance, batchSize);

    /// <summary>Applies a seed with these terms.</summary>
    public async Task SeedAsync(params (string Text, string Category)[] terms)
    {
        Seed = SeedOf("1", terms);
        (await Seeder.SeedAsync(Token)).ShouldBeTrue();
    }

    public async Task<Category> AddCategoryAsync(string name)
    {
        var category = new Category(Guid.NewGuid(), name);
        _ = Ok(await Store.AddCategoryAsync(category, Token));

        return category;
    }

    public async Task<Term> AddTermAsync(string text, Guid category, TermSource source = TermSource.User, TermStatus status = TermStatus.Active)
    {
        var term = new Term(Guid.NewGuid(), text, category, source, status);
        _ = Ok(await Store.AddTermAsync(term, Token));

        return term;
    }

    /// <summary>Puts files in the index: pictures by their extension, other files otherwise.</summary>
    public async Task<List<ClassifiableFile>> AddFilesAsync(params string[] paths)
    {
        await using var context = (await temporary.MigratedAsync()).CreateContext();
        var files = paths.Select(path => new Photo
        {
            ItemId = Guid.NewGuid(), AccountName = "Ada", RelativePath = path, LocalPath = "/photos/" + path, Kind = path.EndsWith(".jpg", StringComparison.Ordinal) ? FileKind.Image : FileKind.Other
        }).ToList();
        context.Photos.AddRange(files);
        _ = await context.SaveChangesAsync(Token);

        return files.ConvertAll(file => new ClassifiableFile(file.ItemId, file.RelativePath));
    }

    /// <summary>Every tag as the file's path, the term's text and who added it.</summary>
    public async Task<List<(string Path, string Term, TagOrigin Origin)>> TagsAsync()
    {
        await using var context = Database.CreateContext();
        var rows = await (from tag in context.FileTags
                          join file in context.Photos.IgnoreQueryFilters() on tag.ItemId equals file.ItemId
                          join term in context.Terms on tag.TermId equals term.Id
                          orderby file.RelativePath, term.Text
                          select new { file.RelativePath, term.Text, tag.Origin }).ToListAsync(Token);

        return rows.ConvertAll(row => (row.RelativePath, row.Text, row.Origin));
    }

    /// <summary>Makes every write of tags fail until <see cref="AllowTagsAsync"/>.</summary>
    public Task RefuseTagsAsync() => ExecuteAsync("CREATE TRIGGER RefuseTags BEFORE INSERT ON FileTags BEGIN SELECT RAISE(FAIL, 'refused'); END");

    public Task AllowTagsAsync() => ExecuteAsync("DROP TRIGGER RefuseTags");

    public async Task ExecuteAsync(string sql)
    {
        await using var context = (await temporary.MigratedAsync()).CreateContext();
        _ = await context.Database.ExecuteSqlRawAsync(sql, Token);
    }

    public void Dispose()
    {
        Reclassifier.Dispose();
        Suggestions.Dispose();
        Vocabulary.Dispose();
        temporary.Dispose();
    }
}
