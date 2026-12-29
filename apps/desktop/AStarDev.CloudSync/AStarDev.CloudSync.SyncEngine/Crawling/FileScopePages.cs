using System.Security.Cryptography;
using System.Text;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>
/// Follows a scope that names one file. Providers list and report changes per folder, so the file is read on its own each round and compared with the last round, and the difference is handed on as the snapshot and delta pages a folder scope would give.
/// </summary>
internal static class FileScopePages
{
    private static readonly DeltaToken notSeen = new("file:not-seen");
    private static readonly DeltaToken gone = new("file:gone");

    /// <summary>The whole listing of a file scope: empty, with a token that makes the first delta round, which follows the crawl at once, report the file.</summary>
    public static ProviderSnapshotPage Listing { get; } = new([], null, notSeen);

    /// <summary>Reads the file and reports what changed since the token was issued.</summary>
    /// <param name="provider">Reads the file.</param>
    /// <param name="account">The account whose drive holds it.</param>
    /// <param name="scope">The file scope.</param>
    /// <param name="token">The token of the last round.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>One page with the new token: empty when the file is as it was, a delete when it is gone, otherwise the file as it is now. A file no longer found by id is looked for at the scope's path, because an upload after a delete, or an app that saves by replacing, gives the file a new id;
    /// the page then holds the delete of the old one and the new file. Otherwise the <see cref="ProviderError"/> met.</returns>
    public static async Task<Result<ProviderDeltaPage, ProviderError>> ChangesAsync(ICloudProvider provider, string account, SyncScope scope, DeltaToken token, CancellationToken cancellationToken)
        => (await provider.GetFileAsync(account, scope.RemoteRootId, cancellationToken)
            .BindAsync(found => found is Option<ProviderItem>.Some || string.IsNullOrEmpty(scope.Path.Value)
                ? Task.FromResult<Result<Option<ProviderItem>, ProviderError>>(new Ok<Option<ProviderItem>, ProviderError>(found))
                : provider.FindFileAsync(account, scope.Path, cancellationToken)))
            .Map(current => PageOf(scope, token, current));

    private static ProviderDeltaPage PageOf(SyncScope scope, DeltaToken token, Option<ProviderItem> current)
    {
        var next = current.Match(TokenOf, () => gone);

        return new ProviderDeltaPage(next == token ? [] : current.Match(file => ChangesTo(scope, file), () => [Deleted(scope)]), null, next);
    }

    private static IReadOnlyList<ProviderChange> ChangesTo(SyncScope scope, ProviderItem file)
    {
        var now = new ProviderChange(ChangeKind.Modified, file.RemoteItemId, file);

        return file.RemoteItemId == scope.RemoteRootId ? [now] : [Deleted(scope), now];
    }

    private static ProviderChange Deleted(SyncScope scope) => new(ChangeKind.Deleted, scope.RemoteRootId);

    private static DeltaToken TokenOf(ProviderItem file)
    {
        var parent = file.ParentRemoteItemId.Match(id => id.Value, () => string.Empty);
        var facts = string.Join('\n', file.RemoteItemId.Value, file.Path.Value, parent, file.Size, file.ModifiedUtc.UtcTicks, file.ContentHash.GetValueOrDefault(string.Empty));

        return new DeltaToken($"file:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(facts)))}");
    }
}
