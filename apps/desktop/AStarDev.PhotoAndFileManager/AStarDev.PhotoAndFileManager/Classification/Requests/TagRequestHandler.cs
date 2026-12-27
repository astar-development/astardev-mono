using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Contracts;
using AStarDev.PhotoAndFileManager.Daemon;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Classification.Requests;

/// <summary>Tags and untags files for other programs, and keeps the latest request's result for <see cref="GetTaggingResult"/>.</summary>
/// <param name="store">Holds the files, terms and tags.</param>
/// <param name="folders">Tells whether a file that is not in the index can still get there.</param>
/// <param name="logger">Receives counts and failures, never paths or tags.</param>
internal sealed class TagRequestHandler(ClassificationStore store, SyncedFolders folders, ILogger<TagRequestHandler> logger)
{
    private volatile Tuple<Guid, TaggingResult>? latest;

    /// <summary>Tags every file that is in the index.</summary>
    public Task<Result<CommandResult, IpcError>> HandleAsync(TagFiles command, CancellationToken cancellationToken)
        => AnswerAsync(command.RequestId, command.Files, TaggingOutcome.Tagged, store.TagPathsAsync, cancellationToken);

    /// <summary>Removes the named tags from every file that is in the index.</summary>
    public Task<Result<CommandResult, IpcError>> HandleAsync(UntagFiles command, CancellationToken cancellationToken)
        => AnswerAsync(command.RequestId, command.Files, TaggingOutcome.Untagged, store.UntagPathsAsync, cancellationToken);

    /// <summary>The latest request's result, or <see cref="HandlerFailed"/> when another one is asked for.</summary>
    public Task<Result<TaggingResult, IpcError>> HandleAsync(GetTaggingResult query, CancellationToken cancellationToken)
        => Task.FromResult<Result<TaggingResult, IpcError>>(latest is { } held && held.Item1 == query.RequestId
            ? new Ok<TaggingResult, IpcError>(held.Item2)
            : new Fail<TaggingResult, IpcError>(new HandlerFailed("The result of that request is no longer available.")));

    private async Task<Result<CommandResult, IpcError>> AnswerAsync(
        Guid requestId, IReadOnlyList<FileToTag> files, TaggingOutcome done, Func<IReadOnlyList<PathTerms>, CancellationToken, Task<Result<HashSet<string>, ClassificationError>>> change, CancellationToken cancellationToken)
    {
        if (files.Count == 0) return Answer(CommandOutcome.ValidationError, "Name at least one file.");

        // The JSON of another program can leave anything out.
        if (files.Any(file => file?.Path is null || file.Path.Contains('\0') || file.Tags is null || file.Tags.Any(tag => tag?.Text is null || tag.Category is null)))
            return Answer(CommandOutcome.ValidationError, "Give every file a valid path and tags, and every tag a text and a category.");

        var paths = files.Select(file => Path.IsPathFullyQualified(file.Path) ? Path.GetFullPath(file.Path) : file.Path).ToList();
        var changed = await change([.. files.Zip(paths, (file, path) => new PathTerms(path, [.. file.Tags.Select(tag => (tag.Category, tag.Text))]))], cancellationToken);
        if (changed is Fail<HashSet<string>, ClassificationError> failed)
        {
            ClassificationLog.TagRequestFailed(logger, failed.Error.Reason);

            return Answer(CommandOutcome.Rejected, "The photo and file manager could not store the tags.");
        }

        var known = ((Ok<HashSet<string>, ClassificationError>)changed).Value;
        List<string> missing = [.. paths.Where(path => !known.Contains(path))];
        // When CloudSync cannot tell, no path counts as outside: the caller drops those for good.
        HashSet<string> outside = missing.Count > 0 && await folders.OutsideAsync(missing, cancellationToken) is Ok<HashSet<string>, IpcError> answered ? answered.Value : [];
        TaggedPath[] result = [.. files.Zip(paths, (file, path) => new TaggedPath(file.Path, known.Contains(path) ? done : outside.Contains(path) ? TaggingOutcome.Outside : TaggingOutcome.NotYetKnown))];
        latest = Tuple.Create(requestId, new TaggingResult(result));
        ClassificationLog.TagRequestDone(logger, done, result.Count(file => file.Outcome == done), result.Count(file => file.Outcome == TaggingOutcome.NotYetKnown), result.Count(file => file.Outcome == TaggingOutcome.Outside));

        return Answer(CommandOutcome.Accepted);
    }

    private static Ok<CommandResult, IpcError> Answer(CommandOutcome outcome, string? message = null) => new(new CommandResult(outcome, message));
}
