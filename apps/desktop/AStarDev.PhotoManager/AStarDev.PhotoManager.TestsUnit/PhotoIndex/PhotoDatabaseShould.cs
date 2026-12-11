using AStarDev.PhotoManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoManager.TestsUnit.PhotoIndex;

public sealed class PhotoDatabaseShould : IDisposable
{
    private readonly TemporaryPhotoDatabase temporary = new();

    [Fact]
    public void live_under_xdg_data_home()
        => PhotoDatabase.DefaultPath("/data", "/home/ada").ShouldBe("/data/astardev-photomanager/photos.db");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void live_under_the_home_local_share_folder_when_xdg_data_home_is_unset(string? xdgDataHome)
        => PhotoDatabase.DefaultPath(xdgDataHome, "/home/ada").ShouldBe("/home/ada/.local/share/astardev-photomanager/photos.db");

    [Fact]
    public async Task create_its_folder_and_tables_in_write_ahead_log_mode()
    {
        var database = await temporary.MigratedAsync();

        await using var context = database.CreateContext();
        var mode = await context.Database.SqlQueryRaw<string>("SELECT journal_mode AS Value FROM pragma_journal_mode").SingleAsync(TestContext.Current.CancellationToken);
        var tables = await context.Database.SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type = 'table'").ToListAsync(TestContext.Current.CancellationToken);
        mode.ShouldBe("wal");
        tables.ShouldContain("Photos");
        tables.ShouldContain("Settings");
        tables.ShouldContain("SyncState");
        (await context.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    public void Dispose() => temporary.Dispose();
}
