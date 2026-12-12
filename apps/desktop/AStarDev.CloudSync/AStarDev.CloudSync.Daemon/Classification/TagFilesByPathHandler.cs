using AStarDev.CloudSync.Classification;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;
using Refusal = (string Message, AStarDev.CloudSync.Errors.ErrorCode Code);

namespace AStarDev.CloudSync.Daemon;

/// <summary>
/// Answers <see cref="TagFilesByPath"/>: finds each path's stored files through the sync jobs, their scopes and the <see cref="IItemStateStore"/>, finds or adds the terms through the <see cref="IClassificationTagger"/>,
/// and links them as user links, which no reclassify removes. Answers <see cref="UntagFilesByPath"/> the same way, but finds the terms without adding any and removes the links, recording each in the audit trail.
/// Holds the latest tagging's or untagging's result for <see cref="GetFileTagging"/>.
/// </summary>
internal sealed class TagFilesByPathHandler(
    ISyncJobStore jobs,
    ISyncScopeStore scopes,
    IItemStateStore items,
    IClassificationTagger tagger,
    IFileClassificationStore links,
    IDatabaseState databaseState,
    AuditJournal audit,
    ILogger<TagFilesByPathHandler> logger)
{
    /// <summary>The audit trail's event type for a link removed by <see cref="UntagFilesByPath"/>.</summary>
    public const string TagRemovedEvent = "FileTagRemoved";

    private readonly Lock gate = new();
    private (Guid Id, FileTaggingView View)? latest;

    /// <summary>Tags every path it can.</summary>
    /// <returns>
    /// <see cref="CommandOutcome.Accepted"/> once every path was tried, <see cref="CommandOutcome.Rejected"/> with a message for the user in recovery mode or when a store fails, or <see cref="CommandOutcome.ValidationError"/> when no file is named.
    /// Cancellation propagates as <see cref="OperationCanceledException"/>.
    /// </returns>
    public async Task<Result<CommandResult, IpcError>> HandleAsync(TagFilesByPath command, CancellationToken cancellationToken)
    {
        if (command.Files.Count == 0) return Answer(CommandOutcome.ValidationError, "Name at least one file to tag.");
        if (databaseState.Mode == DatabaseMode.Recovery) return Answer(CommandOutcome.Rejected, "Files cannot be tagged while the database is in recovery mode.");

        var tagged = await LocateAsync(command.Files, cancellationToken).BindAsync(located => LinkAsync(command.Files, located, cancellationToken));
        if (tagged is Fail<PathTaggingView[], Refusal> failed) return Refuse(failed.Error);

        var view = new FileTaggingView(((Ok<PathTaggingView[], Refusal>)tagged).Value);
        DaemonLog.FilesTaggedByPath(logger, Count(view, PathTaggingOutcome.Tagged), Count(view, PathTaggingOutcome.NotYetKnown), Count(view, PathTaggingOutcome.OutsideScope));
        lock (gate) latest = (command.TaggingId, view);

        return Answer(CommandOutcome.Accepted);
    }

    /// <summary>Removes the named tags from every path it can.</summary>
    /// <returns>The same outcomes as tagging. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<CommandResult, IpcError>> HandleAsync(UntagFilesByPath command, CancellationToken cancellationToken)
    {
        if (command.Files.Count == 0) return Answer(CommandOutcome.ValidationError, "Name at least one file to untag.");
        if (databaseState.Mode == DatabaseMode.Recovery) return Answer(CommandOutcome.Rejected, "Files cannot be untagged while the database is in recovery mode.");

        var untagged = await LocateAsync(command.Files, cancellationToken).BindAsync(located => UnlinkAsync(command.Files, located, cancellationToken));
        if (untagged is Fail<(PathTaggingView[] Views, int Removed), Refusal> failed) return Refuse(failed.Error);

        var (views, removed) = ((Ok<(PathTaggingView[] Views, int Removed), Refusal>)untagged).Value;
        var view = new FileTaggingView(views);
        DaemonLog.FilesUntaggedByPath(logger, removed, Count(view, PathTaggingOutcome.Untagged), Count(view, PathTaggingOutcome.NotYetKnown), Count(view, PathTaggingOutcome.OutsideScope));
        lock (gate) latest = (command.TaggingId, view);

        return Answer(CommandOutcome.Accepted);
    }

    /// <summary>Returns what the latest tagging did to each path.</summary>
    /// <returns>The result, or <see cref="HandlerFailed"/> when the tagging asked for is not the latest.</returns>
    public Task<Result<FileTaggingView, IpcError>> HandleAsync(GetFileTagging query, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            return Task.FromResult<Result<FileTaggingView, IpcError>>(latest is { } held && held.Id == query.TaggingId
                ? new Ok<FileTaggingView, IpcError>(held.View)
                : new Fail<FileTaggingView, IpcError>(new HandlerFailed("The result of that tagging is no longer available.")));
        }
    }

    private async Task<Result<PathItems[], Refusal>> LocateAsync(IReadOnlyList<PathTags> files, CancellationToken cancellationToken)
    {
        var listed = await jobs.ListAsync(cancellationToken);
        if (listed is Fail<IReadOnlyList<SyncJob>, StoreError> unread) return Failed(unread.Error, "sync jobs");

        var stored = (Ok<IReadOnlyList<SyncJob>, StoreError>)listed;

        var located = files.Select(_ => new PathItems()).ToArray();
        foreach (var job in stored.Value)
        {
            var scoped = await scopes.ListAsync(job.Id, cancellationToken);
            if (scoped is Fail<IReadOnlyList<SyncScope>, StoreError> unscoped) return Failed(unscoped.Error, "sync scopes");

            var jobScopes = (Ok<IReadOnlyList<SyncScope>, StoreError>)scoped;

            var covered = files.Select((file, index) => (Index: index, Path: RelativeTo(job.LocalRootPath, file.Path)))
                .Where(file => file.Path is { } path && ScopeCoverage.Covers(jobScopes.Value, path))
                .Select(file => (file.Index, Path: file.Path!.Value)).ToList();
            if (covered.Count == 0) continue;

            var found = await items.ListAtPathsAsync(job.Id, [.. covered.Select(file => file.Path).Distinct()], cancellationToken);
            if (found is Fail<IReadOnlyList<StoredItem>, StoreError> unfound) return Failed(unfound.Error, "synced files");

            var byPath = ((Ok<IReadOnlyList<StoredItem>, StoreError>)found).Value.ToLookup(item => item.Path);
            foreach (var (index, path) in covered)
            {
                located[index].Covered = true;
                located[index].Items.AddRange(byPath[path].Select(item => item.ItemId));
            }
        }

        return new Ok<PathItems[], Refusal>(located);
    }

    // shortcut: one store call per link, fine for the few tags of each downloaded file; add a bulk link write if large batches get slow.
    private async Task<Result<PathTaggingView[], Refusal>> LinkAsync(IReadOnlyList<PathTags> files, PathItems[] located, CancellationToken cancellationToken)
    {
        ExternalTag[] tags = [.. files.Where((_, index) => located[index].Items.Count > 0).SelectMany(file => file.Tags).Select(tag => new ExternalTag(tag.Text, tag.Category)).Distinct()];
        var found = await tagger.FindOrAddExternalAsync(tags, cancellationToken);
        if (found is Fail<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError> unsaved) return Failed(unsaved.Error, "saved", "terms");

        var terms = ((Ok<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError>)found).Value;
        var results = new PathTaggingView[files.Count];
        for (var index = 0; index < files.Count; index++)
        {
            var outcome = located[index] switch
            {
                { Covered: false } => PathTaggingOutcome.OutsideScope,
                { Items.Count: 0 } => PathTaggingOutcome.NotYetKnown,
                _ => PathTaggingOutcome.Tagged
            };
            foreach (var termId in outcome == PathTaggingOutcome.Tagged ? files[index].Tags.Select(tag => new ExternalTag(tag.Text, tag.Category)).Where(terms.ContainsKey).Select(tag => terms[tag]).Distinct() : [])
            {
                foreach (var itemId in located[index].Items)
                {
                    var linked = await links.AssignUserLinkAsync(itemId, termId, cancellationToken);
                    if (linked is Fail<Unit, ClassificationError> { Error.Value: ItemNotFound }) outcome = PathTaggingOutcome.NotYetKnown;
                    else if (linked is Fail<Unit, ClassificationError> unlinked) return Failed(unlinked.Error, "saved", "file's terms");
                }
            }

            results[index] = new PathTaggingView(files[index].Path, outcome);
        }

        return new Ok<PathTaggingView[], Refusal>(results);
    }

    private async Task<Result<(PathTaggingView[] Views, int Removed), Refusal>> UnlinkAsync(IReadOnlyList<PathTags> files, PathItems[] located, CancellationToken cancellationToken)
    {
        ExternalTag[] tags = [.. files.Where((_, index) => located[index].Items.Count > 0).SelectMany(file => file.Tags).Select(tag => new ExternalTag(tag.Text, tag.Category)).Distinct()];
        var found = await tagger.FindExternalAsync(tags, cancellationToken);
        if (found is Fail<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError> unread) return new Fail<(PathTaggingView[], int), Refusal>(Failed(unread.Error, "read", "terms").Error);

        var terms = ((Ok<IReadOnlyDictionary<ExternalTag, TermId>, ClassificationError>)found).Value;
        var results = new PathTaggingView[files.Count];
        var removed = 0;
        for (var index = 0; index < files.Count; index++)
        {
            var outcome = located[index] switch
            {
                { Covered: false } => PathTaggingOutcome.OutsideScope,
                { Items.Count: 0 } => PathTaggingOutcome.NotYetKnown,
                _ => PathTaggingOutcome.Untagged
            };
            var named = outcome == PathTaggingOutcome.Untagged ? files[index].Tags.Select(tag => new ExternalTag(tag.Text, tag.Category)).Where(terms.ContainsKey).Distinct() : [];
            foreach (var tag in named)
            {
                foreach (var itemId in located[index].Items)
                {
                    var unlinked = await links.RemoveLinkAsync(itemId, terms[tag], cancellationToken);
                    if (unlinked is Fail<bool, ClassificationError> notUnlinked) return new Fail<(PathTaggingView[], int), Refusal>(Failed(notUnlinked.Error, "saved", "file's terms").Error);
                    if (unlinked is not Ok<bool, ClassificationError> { Value: true }) continue;

                    removed++;
                    await audit.RecordAsync(TagRemovedEvent, itemId.Value, new { itemId = itemId.Value, termId = terms[tag].Value, term = tag.Text, category = tag.CategoryName }, cancellationToken);
                }
            }

            results[index] = new PathTaggingView(files[index].Path, outcome);
        }

        return new Ok<(PathTaggingView[], int), Refusal>((results, removed));
    }

    // A path under the job's local root, with / separators, or null when the path is relative or lies elsewhere.
    private static RelativePath? RelativeTo(string localRoot, string path)
    {
        if (!Path.IsPathFullyQualified(path)) return null;

        var relative = Path.GetRelativePath(Path.GetFullPath(localRoot), Path.GetFullPath(path));

        return relative == "." || relative == ".." || relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) || Path.IsPathRooted(relative)
            ? null
            : new RelativePath(relative.Replace(Path.DirectorySeparatorChar, '/'));
    }

    private static int Count(FileTaggingView view, PathTaggingOutcome outcome) => view.Files.Count(file => file.Outcome == outcome);

    private static Fail<PathTaggingView[], Refusal> Failed(ClassificationError error, string failedAction, string subject)
        => new((ClassificationErrorMessages.Describe(error, failedAction, subject), ErrorInfo.CodeOf(error.Value)));

    private static Fail<PathItems[], Refusal> Failed(StoreError error, string subject)
        => new((StoreErrorMessages.Describe(error, "read", subject), ErrorInfo.CodeOf(error.Value)));

    private Ok<CommandResult, IpcError> Refuse(Refusal refusal)
    {
        DaemonLog.TagFilesByPathRefused(logger, refusal.Message, refusal.Code);

        return Answer(CommandOutcome.Rejected, refusal.Message);
    }

    private static Ok<CommandResult, IpcError> Answer(CommandOutcome outcome, string? message = null) => new(new CommandResult(outcome, message));

    private sealed class PathItems
    {
        public bool Covered { get; set; }

        public List<ItemId> Items { get; } = [];
    }
}
