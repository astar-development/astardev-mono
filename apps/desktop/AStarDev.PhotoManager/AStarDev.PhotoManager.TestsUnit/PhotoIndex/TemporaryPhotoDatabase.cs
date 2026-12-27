using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.PhotoIndex;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoManager.TestsUnit.PhotoIndex;

/// <summary>A photo index database in a folder of its own under the temp folder, deleted again on dispose.</summary>
internal sealed class TemporaryPhotoDatabase : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), $"photo-index-{Guid.NewGuid():N}");

    public TemporaryPhotoDatabase() => Database = new PhotoDatabase(Path.Combine(folder, "photos.db"));

    public PhotoDatabase Database { get; }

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
