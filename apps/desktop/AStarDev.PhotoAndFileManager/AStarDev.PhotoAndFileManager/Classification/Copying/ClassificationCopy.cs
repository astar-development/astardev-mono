using System.Text.Json;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Daemon;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Classification.Copying;

/// <summary>
/// Copies CloudSync's categories, terms and user tags into the photo index, once. Terms keep their ids, so album rules that name one still work.
/// Nothing else adds a term or tag before it has finished (see <see cref="ClassificationReady"/>), but it never relies on that: an attempt only adds, or brings up to date what CloudSync sent before, and deletes nothing.
/// </summary>
/// <param name="create">Creates a new, unconnected IPC client.</param>
/// <param name="database">The photo index.</param>
/// <param name="logger">Receives counts and failures, never terms.</param>
internal sealed class ClassificationCopy(Func<IIpcClient> create, PhotoDatabase database, ILogger<ClassificationCopy> logger)
{
    private const string ProgressKey = "Classification:Copy";
    private const int TermsPerPage = 500;

    // The terms sent, as a table; a category goes by its name, because the user can have one of that name under another id.
    private const string SentTerms = """
        (SELECT json_extract(value, '$[0]') AS Id, json_extract(value, '$[1]') AS Text, Categories.Id AS CategoryId, json_extract(value, '$[3]') AS Source, json_extract(value, '$[4]') AS Status
            FROM json_each({0}) JOIN Categories ON Categories.Name = json_extract(value, '$[2]')) AS sent
        """;

    // The files and terms of a page of tags, by the keys tags are stored under.
    private const string SentTags = "json_each({0}) JOIN Photos ON Photos.ItemId = json_extract(value, '$[0]') JOIN Terms ON Terms.Id = json_extract(value, '$[1]')";

    // How CloudSync's IPC server answers a request it does not know.
    private const string NotHandled = "No handler is mapped for ";

    private volatile CopyStatus status = new(CopyState.Starting);

    /// <summary>Raised when <see cref="Status"/> changes, on the thread that does the work.</summary>
    public event Action? Changed;

    /// <summary>How far the copy is.</summary>
    public CopyStatus Status => status;

    /// <summary>Copies from where the last run stopped. Does nothing once the copy has finished.</summary>
    /// <returns>Whether it has finished; when not, <see cref="Status"/> says why and it can be run again. Only cancellation is thrown.</returns>
    public async Task<bool> RunAsync(CancellationToken cancellationToken)
    {
        var outcome = (await database.ReadAsync(LoadAsync, cancellationToken)).MapError(IpcError (reason) => new HandlerFailed(reason));
        var last = (await outcome.BindAsync(async Task<Result<CopyStatus, IpcError>> (saved) => saved switch
        {
            { Progress.IsFinished: true } => saved.Progress,
            { Indexed: false } => saved.Progress with { State = CopyState.WaitingForIndex },
            _ => await ConnectAndCopyAsync(saved.Progress, cancellationToken)
        })).Match(done => done, error => error is HandlerFailed failed ? Status with { State = CopyState.Failed, Reason = failed.Message } : Status with { State = CopyState.WaitingForCloudSync });
        Report(last);
        if (last.State is CopyState.Complete or CopyState.Incomplete) ClassificationLog.Copied(logger, last.State, last.TermsStored, last.TermsSent, last.TagsStored, last.TagsSent);
        if (last.State == CopyState.Failed) ClassificationLog.CopyFailed(logger);

        return last.IsFinished;
    }

    private static async Task<(CopyStatus Progress, bool Indexed)> LoadAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
        => (await context.Settings.AsNoTracking().SingleOrDefaultAsync(setting => setting.Key == ProgressKey, cancellationToken) is { } saved
                ? JsonSerializer.Deserialize<CopyStatus>(saved.Value)!
                : new CopyStatus(CopyState.Copying),
            // Set by the first complete listing of every kind of file.
            await context.SyncState.AnyAsync(state => state.ChangeCursor != null, cancellationToken));

    private Task<Result<CopyStatus, IpcError>> ConnectAndCopyAsync(CopyStatus progress, CancellationToken cancellationToken)
        => DaemonConnection.OpenAsync(create, cancellationToken).BindAsync(async Task<Result<CopyStatus, IpcError>> (client) =>
        {
            await using (client)
            {
                var copied = await CopyAsync(client, progress, cancellationToken);

                return copied is Fail<CopyStatus, IpcError> { Error: HandlerFailed { Message: var message } } && message.StartsWith(NotHandled, StringComparison.Ordinal)
                    ? await StoreAsync(StopAsync, cancellationToken)
                    : copied;
            }
        });

    private async Task<Result<CopyStatus, IpcError>> CopyAsync(IIpcClient client, CopyStatus progress, CancellationToken cancellationToken)
    {
        if (progress.After is null)
        {
            var read = await ReadTermsAsync(client, cancellationToken);
            if (read is Fail<ClassificationTermsView, IpcError> { Error: var refused }) return refused;

            var started = await StoreAsync((context, token) => StoreTermsAsync(context, ((Ok<ClassificationTermsView, IpcError>)read).Value, token), cancellationToken);
            if (started is not Ok<CopyStatus, IpcError> { Value: var fresh }) return started;

            progress = fresh;
        }

        Report(progress with { State = CopyState.Copying });
        for (var more = true; more;)
        {
            var asked = await client.QueryAsync(new ListUserFileTags(progress.After), cancellationToken);
            if (asked is Fail<UserFileTagsView, IpcError> unlisted) return unlisted.Error;

            var page = ((Ok<UserFileTagsView, IpcError>)asked).Value;
            more = page.HasMore;
            var before = progress;
            var stored = await StoreAsync((context, token) => StoreTagsAsync(context, before, page, token), cancellationToken);
            if (stored is not Ok<CopyStatus, IpcError> { Value: var after }) return stored;

            Report(progress = after);
        }

        return await CheckAsync(client, progress, cancellationToken);
    }

    // Asks for everything again: a tag added behind the page being read was never sent, and a file that left the index meanwhile took its tags along.
    // Looks for each tag instead of counting what is stored, because the user's own tags are stored there too.
    private async Task<Result<CopyStatus, IpcError>> CheckAsync(IIpcClient client, CopyStatus progress, CancellationToken cancellationToken)
    {
        var asked = await client.QueryAsync(new GetClassificationTerms(Take: 1), cancellationToken);
        if (asked is not Ok<ClassificationTermsView, IpcError> { Value.Total: var terms }) return ((Fail<ClassificationTermsView, IpcError>)asked).Error;

        var (held, stored) = (0L, 0L);
        UserFileTagView? after = null;
        for (var more = true; more;)
        {
            var listed = await client.QueryAsync(new ListUserFileTags(after), cancellationToken);
            if (listed is not Ok<UserFileTagsView, IpcError> { Value: var page }) return ((Fail<UserFileTagsView, IpcError>)listed).Error;

            var found = (await database.ReadAsync((context, token) => CountStoredAsync(context, page, token), cancellationToken)).MapError(IpcError (reason) => new HandlerFailed(reason));
            if (found is not Ok<int, IpcError> { Value: var count }) return ((Fail<int, IpcError>)found).Error;

            (held, stored, after, more) = (held + page.Tags.Count, stored + count, page.Tags.Count == 0 ? after : page.Tags[^1], page.HasMore);
        }

        var complete = terms == progress.TermsStored && held == progress.TagsSent && held == stored;

        return await StoreAsync((_, _) => Task.FromResult(progress with { State = complete ? CopyState.Complete : CopyState.Incomplete, TagsStored = stored, After = null }), cancellationToken);
    }

    private static Task<int> CountStoredAsync(PhotoIndexDbContext context, UserFileTagsView page, CancellationToken cancellationToken)
        => context.Database.SqlQueryRaw<int>($"SELECT count(*) AS Value FROM {SentTags} JOIN FileTags ON FileTags.FileKey = Photos.FileKey AND FileTags.TermKey = Terms.TermKey WHERE FileTags.Origin = 'User'", Rows(page))
            .SingleAsync(cancellationToken);

    // EF stores a Guid as upper-case text.
    private static string Key(Guid id) => id.ToString().ToUpperInvariant();

    private static string Rows(UserFileTagsView page) => JsonSerializer.Serialize(page.Tags.Select(tag => new[] { Key(tag.ItemId), Key(tag.TermId) }));

    // CloudSync holds no classifications any more, so waiting for the rest would never end. What it had sent stays.
    private static async Task<CopyStatus> StopAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        var (progress, _) = await LoadAsync(context, cancellationToken);
        if (progress.TagsStored == 0)
        {
            // The place, people and AI tags noted as sent went to CloudSync and did not come back, so they are stored again.
            _ = await context.Database.ExecuteSqlAsync($"UPDATE Photos SET TaggedTown = NULL, TaggedCountry = NULL WHERE TaggedTown IS NOT NULL OR TaggedCountry IS NOT NULL", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM PersonTags", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync($"UPDATE PhotoTags SET Sent = 0 WHERE Sent", cancellationToken);
        }

        return progress with { State = CopyState.NotNeeded, After = null };
    }

    private static async Task<Result<ClassificationTermsView, IpcError>> ReadTermsAsync(IIpcClient client, CancellationToken cancellationToken)
    {
        List<ClassificationTermView> terms = [];
        while (true)
        {
            var asked = await client.QueryAsync(new GetClassificationTerms(Skip: terms.Count, Take: TermsPerPage), cancellationToken);
            if (asked is not Ok<ClassificationTermsView, IpcError> { Value: var page }) return asked;

            terms.AddRange(page.Terms);
            if (page.Terms.Count == 0 || terms.Count >= page.Total) return page with { Terms = terms };
        }
    }

    private static async Task<CopyStatus> StoreTermsAsync(PhotoIndexDbContext context, ClassificationTermsView sent, CancellationToken cancellationToken)
    {
        var categories = JsonSerializer.Serialize(sent.Categories.Select(category => new[] { Key(category.Id), category.Name }));
        _ = await context.Database.ExecuteSqlAsync($"INSERT OR IGNORE INTO Categories (Id, Name) SELECT json_extract(value, '$[0]'), json_extract(value, '$[1]') FROM json_each({categories})", cancellationToken);
        _ = await context.Database.ExecuteSqlAsync($"""
            UPDATE OR IGNORE Categories SET Name = json_extract(value, '$[1]') FROM json_each({categories}) WHERE Categories.Id = json_extract(value, '$[0]') AND Categories.Name <> json_extract(value, '$[1]')
            """, cancellationToken);

        var names = sent.Categories.ToDictionary(category => category.Id, category => category.Name);
        // Read a page at a time by position, so a change meanwhile can send one twice.
        var terms = JsonSerializer.Serialize(sent.Terms.DistinctBy(term => term.Id).Select(term => new[]
        {
            Key(term.Id), term.Text, names[term.CategoryId],
            (Enum.TryParse<TermSource>(term.Source, true, out var source) ? source : TermSource.External).ToString(), (term.Ignored ? TermStatus.Ignored : TermStatus.Active).ToString()
        }));
        // The user's own term of that name keeps its tags and becomes CloudSync's term, whose id album rules name and the tags still to come carry.
        _ = await context.Database.ExecuteSqlRawAsync(
            $"UPDATE OR IGNORE Terms SET Id = sent.Id FROM {SentTerms} WHERE Terms.CategoryId = sent.CategoryId AND Terms.Text = sent.Text AND Terms.Id <> sent.Id", [terms], cancellationToken);
        _ = await context.Database.ExecuteSqlRawAsync($"""
            UPDATE OR IGNORE Terms SET Text = sent.Text, CategoryId = sent.CategoryId, Source = sent.Source, Status = sent.Status FROM {SentTerms}
            WHERE Terms.Id = sent.Id AND (Terms.Text, Terms.CategoryId, Terms.Source, Terms.Status) <> (sent.Text, sent.CategoryId, sent.Source, sent.Status)
            """, [terms], cancellationToken);
        _ = await context.Database.ExecuteSqlRawAsync(
            $"INSERT OR IGNORE INTO Terms (Id, Text, CategoryId, Source, Status) SELECT Id, Text, CategoryId, Source, Status FROM {SentTerms}", [terms], cancellationToken);
        var stored = await context.Database.SqlQueryRaw<int>(
            $"SELECT count(*) AS Value FROM {SentTerms} JOIN Terms ON Terms.Id = sent.Id AND Terms.Text = sent.Text AND Terms.CategoryId = sent.CategoryId", terms).SingleAsync(cancellationToken);

        return new CopyStatus(CopyState.Copying, sent.Total, stored);
    }

    private static async Task<CopyStatus> StoreTagsAsync(PhotoIndexDbContext context, CopyStatus progress, UserFileTagsView page, CancellationToken cancellationToken)
    {
        var rows = Rows(page);
        var stored = await context.Database.ExecuteSqlRawAsync($"""
            INSERT INTO FileTags (FileKey, TermKey, Origin) SELECT Photos.FileKey, Terms.TermKey, 'User' FROM {SentTags} WHERE true
            ON CONFLICT (FileKey, TermKey) DO UPDATE SET Origin = 'User'
            """, [rows], cancellationToken);
        var withoutFile = stored == page.Tags.Count ? 0 : await context.Database.SqlQuery<long>(
            $"SELECT count(*) AS Value FROM json_each({rows}) WHERE NOT EXISTS (SELECT 1 FROM Photos WHERE Photos.ItemId = json_extract(value, '$[0]'))").SingleAsync(cancellationToken);

        return progress with
        {
            State = CopyState.Copying, TagsTotal = page.Total ?? progress.TagsTotal, TagsSent = progress.TagsSent + page.Tags.Count, TagsStored = progress.TagsStored + stored,
            TagsWithoutFile = progress.TagsWithoutFile + withoutFile, After = page.Tags.Count == 0 ? progress.After : page.Tags[^1]
        };
    }

    // Commits the change and the progress together, so each page counts once.
    private async Task<Result<CopyStatus, IpcError>> StoreAsync(Func<PhotoIndexDbContext, CancellationToken, Task<CopyStatus>> change, CancellationToken cancellationToken)
        => (await database.ReadAsync(async (context, token) =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            var progress = await change(context, token);
            _ = await context.Database.ExecuteSqlAsync($"INSERT INTO Settings (Key, Value) VALUES ({ProgressKey}, {JsonSerializer.Serialize(progress)}) ON CONFLICT (Key) DO UPDATE SET Value = excluded.Value", token);
            await transaction.CommitAsync(token);

            return progress;
        }, cancellationToken)).MapError(IpcError (reason) => new HandlerFailed(reason));

    private void Report(CopyStatus current)
    {
        status = current;
        Changed?.Invoke();
    }
}
