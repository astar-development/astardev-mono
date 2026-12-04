using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Finds where a remote folder sits from the drive root, so a scope can say which local paths it owns.</summary>
internal static class RemoteFolderPaths
{
    private const string DriveRootAlias = "root";

    /// <summary>Asks the provider where the folder sits.</summary>
    /// <param name="provider">Finds the folder.</param>
    /// <param name="account">The provider's identifier for the account whose drive holds the folder; the lookup uses that account's sign-in.</param>
    /// <param name="folder">The provider's id for the folder; the drive root alias <c>root</c> is the drive root and needs no lookup.</param>
    /// <param name="cancellationToken">Cancelling abandons the lookup and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The folder's path from the drive root, empty text for the drive root; <see cref="Permanent"/> when no folder has the id or the lookup failed.</returns>
    public static async Task<Result<RelativePath, ProviderError>> FindAsync(ICloudProvider provider, string account, RemoteItemId folder, CancellationToken cancellationToken)
    {
        if (folder.Value == DriveRootAlias) return new Ok<RelativePath, ProviderError>(new RelativePath(string.Empty));

        if (await provider.GetFolderPathAsync(account, folder, cancellationToken) is not Ok<Option<RelativePath>, ProviderError> found) return new Fail<RelativePath, ProviderError>(new Permanent("The folder could not be listed."));

        return found.Value.Match<Result<RelativePath, ProviderError>>(
            path => new Ok<RelativePath, ProviderError>(path),
            () => new Fail<RelativePath, ProviderError>(new Permanent("The folder was not found in the drive.")));
    }
}
