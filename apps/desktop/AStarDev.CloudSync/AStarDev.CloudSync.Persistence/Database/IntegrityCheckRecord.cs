using System.Globalization;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.Persistence;

/// <summary>Remembers when the database last passed its full integrity check, in a file beside it, and says whether the next start needs another one.</summary>
/// <remarks>The record is not kept in the database, because it must be readable before the database is trusted and must be forgotten when the database is corrupt.</remarks>
internal sealed class IntegrityCheckRecord(IOptions<DatabaseOptions> options, TimeProvider timeProvider)
{
    private static readonly TimeSpan validFor = TimeSpan.FromDays(7);

    private string RecordPath => options.Value.Path + ".checked";

    /// <summary>Finds the last pass when it still counts. Call before the database is opened: SQLite deletes the write-ahead log when the last connection closes, so one left behind means the last stop was not clean.</summary>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>When the last check passed, or none when a check is due: after an unclean stop, or when no check passed in the last seven days.</returns>
    public async Task<Option<DateTimeOffset>> FindValidPassAsync(CancellationToken cancellationToken)
    {
        if (File.Exists(options.Value.Path + "-wal") || !File.Exists(RecordPath)) return Option.None<DateTimeOffset>();

        var text = await File.ReadAllTextAsync(RecordPath, cancellationToken).ConfigureAwait(false);
        var isDate = DateTimeOffset.TryParseExact(text, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var passed);
        var age = timeProvider.GetUtcNow() - passed;

        return isDate && age >= TimeSpan.Zero && age <= validFor ? Option.Some(passed) : Option.None<DateTimeOffset>();
    }

    /// <summary>Records that the check passed now.</summary>
    /// <param name="cancellationToken">Cancelling abandons the write.</param>
    /// <returns>A task that completes when the record is written.</returns>
    public Task SavePassAsync(CancellationToken cancellationToken)
        => File.WriteAllTextAsync(RecordPath, timeProvider.GetUtcNow().ToString("O", CultureInfo.InvariantCulture), cancellationToken);

    /// <summary>Forgets the last pass, so the next start checks again.</summary>
    public void Forget() => File.Delete(RecordPath);
}
