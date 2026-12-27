using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

/// <summary>A photo index database in a folder of its own under the temp folder, deleted again on dispose.</summary>
internal sealed class TemporaryPhotoDatabase : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"photo-index-{Guid.NewGuid():N}");

    public TemporaryPhotoDatabase() => Database = new PhotoDatabase(Path.Combine(folder, "photos.db"));

    public PhotoDatabase Database { get; }

    /// <summary>The categories, terms and tags in the database.</summary>
    public ClassificationStore Classification => new(Database);

    public async Task<PhotoDatabase> MigratedAsync()
    {
        (await Database.MigrateAsync(TestContext.Current.CancellationToken)).ShouldBeOfType<Ok<Unit, string>>();

        return Database;
    }

    public async Task<List<Photo>> PhotosAsync()
    {
        await using var context = Database.CreateContext();

        return await context.Photos.OrderBy(photo => photo.RelativePath).ToListAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Tags a file for the user, adding missing categories and terms.</summary>
    public async Task TagAsync(Guid itemId, params (string Category, string Text)[] terms)
        => (await Classification.ChangeTagsAsync([], [new ItemTerms(itemId, terms)], TestContext.Current.CancellationToken)).ShouldBeOfType<Ok<Unit, ClassificationError>>();

    /// <summary>Gives a term another status.</summary>
    public async Task SetStatusAsync(string text, TermStatus status)
    {
        await using var context = Database.CreateContext();
        (await context.Terms.Where(term => term.Text == text).ExecuteUpdateAsync(setters => setters.SetProperty(term => term.Status, status), TestContext.Current.CancellationToken)).ShouldBe(1);
    }

    /// <summary>Every tagged file, of any kind, by path, with its tags by category and text, such as <c>a.jpg: Place:paris Scene:beach</c>.</summary>
    public async Task<List<string>> TagsAsync()
    {
        await using var context = Database.CreateContext();
        var rows = await (from tag in context.FileTags
                          join photo in context.Photos.IgnoreQueryFilters() on tag.FileKey equals photo.FileKey
                          join category in context.Categories on tag.Term.CategoryId equals category.Id
                          orderby photo.RelativePath, category.Name, tag.Term.Text
                          select new { photo.RelativePath, Tag = $"{category.Name}:{tag.Term.Text}" }).ToListAsync(TestContext.Current.CancellationToken);

        return [.. rows.GroupBy(row => row.RelativePath).Select(file => $"{file.Key}: {string.Join(' ', file.Select(row => row.Tag))}")];
    }

    /// <summary>Takes every tag off every file, behind the back of the code that stored them.</summary>
    public async Task RemoveTagsAsync()
    {
        await using var context = Database.CreateContext();
        _ = await context.FileTags.ExecuteDeleteAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Makes every added tag fail, or with <paramref name="refuse"/> false lets them be added again.</summary>
    public async Task RefuseTagsAsync(bool refuse)
    {
        await using var context = Database.CreateContext();
        _ = await context.Database.ExecuteSqlRawAsync(refuse ? "CREATE TRIGGER RefuseTags BEFORE INSERT ON FileTags BEGIN SELECT RAISE(FAIL, 'refused'); END" : "DROP TRIGGER RefuseTags", TestContext.Current.CancellationToken);
    }

    /// <summary>Writes a photo into a database migrated only part of the way, whose table lacks the newer columns the model has.</summary>
    /// <param name="context">A context on that database.</param>
    /// <param name="itemId">The photo's item id.</param>
    /// <param name="relativePath">The photo's path.</param>
    /// <param name="columns">Values for other columns, as SQLite stores them; required ones left out get an empty or zero value.</param>
    public static async Task InsertBeforeUpgradeAsync(PhotoIndexDbContext context, Guid itemId, string relativePath, Dictionary<string, object> columns)
    {
        var token = TestContext.Current.CancellationToken;
        var required = await context.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('Photos') WHERE \"notnull\" = 1 AND dflt_value IS NULL").ToListAsync(token);
        var values = required.ToDictionary(name => name, name => (object)(name.EndsWith("State", StringComparison.Ordinal) ? "Pending" : name == "TermIds" ? "[]" : "0"));
        foreach (var (name, value) in columns) values[name] = value;
        (values["ItemId"], values["RelativePath"], values["LocalPath"]) = (itemId.ToString().ToUpperInvariant(), relativePath, "/photos/" + relativePath);
        if (!columns.ContainsKey("AccountId")) values["AccountId"] = Guid.Empty.ToString();

        var sql = $"INSERT INTO Photos ({string.Join(", ", values.Keys)}) VALUES ({string.Join(", ", Enumerable.Range(0, values.Count).Select(index => $"{{{index}}}"))})";
        _ = await context.Database.ExecuteSqlRawAsync(sql, values.Values, token);
    }

    /// <summary>Tags a file in a database whose <c>FileTags</c> still holds text ids, adding a missing category and term.</summary>
    /// <param name="context">A context on that database.</param>
    /// <param name="itemId">The file's item id.</param>
    /// <param name="category">The category's name.</param>
    /// <param name="text">The term's text.</param>
    /// <param name="origin">Who tagged the file.</param>
    public static async Task TagBeforeUpgradeAsync(PhotoIndexDbContext context, Guid itemId, string category, string text, TagOrigin origin = TagOrigin.User)
    {
        var token = TestContext.Current.CancellationToken;
        var (item, newCategory, newTerm) = (itemId.ToString().ToUpperInvariant(), Guid.NewGuid().ToString().ToUpperInvariant(), Guid.NewGuid().ToString().ToUpperInvariant());
        _ = await context.Database.ExecuteSqlAsync($"INSERT OR IGNORE INTO Categories (Id, Name) VALUES ({newCategory}, {category})", token);
        _ = await context.Database.ExecuteSqlAsync($"INSERT OR IGNORE INTO Terms (Id, Text, CategoryId, Source, Status) SELECT {newTerm}, {text}, Id, 'User', 'Active' FROM Categories WHERE Name = {category}", token);
        _ = await context.Database.ExecuteSqlAsync($"""
            INSERT INTO FileTags (ItemId, TermId, Origin)
            SELECT {item}, t.Id, {origin.ToString()} FROM Terms t JOIN Categories c ON c.Id = t.CategoryId WHERE c.Name = {category} AND t.Text = {text}
            """, token);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        // A background task of the code under test, such as a thumbnail or wallpaper write, can add a file while the folder is deleted; try again briefly.
        for (var attempt = 1; Directory.Exists(folder); attempt++)
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException) when (attempt < 10)
            {
                Thread.Sleep(50);
            }
        }
    }
}
