using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoManager.Daemon;

/// <summary>Sends tags for files, by local path, to CloudSync with <see cref="TagFilesByPath"/> or <see cref="UntagFilesByPath"/>, and reads which paths CloudSync does not know yet.</summary>
internal static class FileTagging
{
    /// <summary>Attaches, or with <paramref name="untag"/> removes, the tags of <paramref name="files"/>; files without tags are left out.</summary>
    /// <param name="client">A connected IPC client.</param>
    /// <param name="files">The files and their tags; must fit one IPC frame.</param>
    /// <param name="untag">Whether to remove the tags rather than attach them.</param>
    /// <returns>The paths CloudSync does not know yet; or why the command failed.</returns>
    public static async Task<Result<HashSet<string>, string>> SendAsync(IIpcClient client, IEnumerable<PathTags> files, bool untag, CancellationToken cancellationToken)
    {
        List<PathTags> tagged = [.. files.Where(file => file.Tags.Count > 0)];
        if (tagged.Count == 0) return new Ok<HashSet<string>, string>([]);

        var id = Guid.NewGuid();
        var sent = await client.SendAsync(untag ? new UntagFilesByPath(id, tagged) : new TagFilesByPath(id, tagged), cancellationToken);
        if (sent is not Ok<CommandResult, IpcError> { Value.Outcome: CommandOutcome.Accepted }) return new Fail<HashSet<string>, string>(Reason(sent));

        return await client.QueryAsync(new GetFileTagging(id), cancellationToken) switch
        {
            Ok<FileTaggingView, IpcError> view => new Ok<HashSet<string>, string>([.. view.Value.Files.Where(file => file.Outcome == PathTaggingOutcome.NotYetKnown).Select(file => file.Path)]),
            Fail<FileTaggingView, IpcError> failed => new Fail<HashSet<string>, string>(Describe(failed.Error)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    /// <summary>Says why an IPC call failed, in a few words.</summary>
    public static string Describe(IpcError error) => error is HandlerFailed failed ? failed.Message : error.GetType().Name;

    private static string Reason(Result<CommandResult, IpcError> sent)
        => sent switch
        {
            Ok<CommandResult, IpcError> answered => $"{answered.Value.Outcome}: {answered.Value.Message}",
            Fail<CommandResult, IpcError> failed => Describe(failed.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
}
