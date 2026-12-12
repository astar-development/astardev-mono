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
