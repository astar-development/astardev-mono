using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AStarDev.PhotoManager.PhotoIndex;

/// <summary>Opens and migrates the photo manager's own SQLite database file.</summary>
/// <param name="path">The database file; its folder is created when it is migrated.</param>
internal sealed class PhotoDatabase(string path)
{
    private const string ApplicationName = "astardev-photomanager";

    private const string FileName = "photos.db";

    private bool migrated;

    /// <summary>The database file.</summary>
    public string Path { get; } = path;

    /// <summary>Builds <c>&lt;data home&gt;/astardev-photomanager/photos.db</c>; nothing is created on disk.</summary>
    /// <param name="xdgDataHome">The <c>XDG_DATA_HOME</c> value. Null, empty or white space means unset.</param>
    /// <param name="homeDirectory">The user's home folder, used with <c>.local/share</c> when <paramref name="xdgDataHome"/> is unset.</param>
    public static string DefaultPath(string? xdgDataHome, string homeDirectory)
        => System.IO.Path.Combine(string.IsNullOrWhiteSpace(xdgDataHome) ? System.IO.Path.Combine(homeDirectory, ".local", "share") : xdgDataHome, ApplicationName, FileName);

    /// <summary>A new context on the database file. The caller disposes it.</summary>
    public PhotoIndexDbContext CreateContext() => new(new DbContextOptionsBuilder<PhotoIndexDbContext>().UseSqlite($"Data Source={Path}").Options);

    /// <summary>Creates the folder and the database when missing, applies every pending migration and switches the file to write-ahead logging.</summary>
    /// <returns><see cref="Unit"/>; or the reason the database cannot be created or migrated.</returns>
    public Task<Result<Unit, string>> MigrateAsync(CancellationToken cancellationToken)
        => Try.RunAsync(async token =>
        {
            _ = Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
            await using var context = CreateContext();
            await context.Database.MigrateAsync(token);
            _ = await context.Database.ExecuteSqlRawAsync("PRAGMA journal_mode = WAL", token);

            return Unit.Instance;
        }, cancellationToken).ToResultAsync(exception => exception.Message);

    /// <summary>Migrates the database on first use, then runs <paramref name="read"/> on a new context.</summary>
    /// <param name="read">The work to do with the context.</param>
    /// <returns>What <paramref name="read"/> returned; or why the database could not be migrated or read.</returns>
    public async Task<Result<T, string>> ReadAsync<T>(Func<PhotoIndexDbContext, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        if (!migrated && await MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated) return notMigrated.Error;

        migrated = true;

        return await Try.RunAsync(async token =>
        {
            await using var context = CreateContext();

            return await read(context, token);
        }, cancellationToken).ToResultAsync(exception => exception.Message);
    }
}

/// <summary>Lets <c>dotnet ef</c> build the model without starting the app.</summary>
internal sealed class PhotoIndexDesignTimeDbContextFactory : IDesignTimeDbContextFactory<PhotoIndexDbContext>
{
    /// <inheritdoc/>
    public PhotoIndexDbContext CreateDbContext(string[] args) => new PhotoDatabase("design-time.db").CreateContext();
}
