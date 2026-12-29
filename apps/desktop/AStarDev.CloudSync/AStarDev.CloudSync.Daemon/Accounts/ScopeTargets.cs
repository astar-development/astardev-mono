using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Finds where a remote folder or file sits from the drive root, so a scope can say which local paths it owns.</summary>
internal static class ScopeTargets
{
    private const string DriveRootAlias = "root";

    /// <summary>Asks the provider where the item sits: as a folder first, then as a file.</summary>
    /// <param name="provider">Finds the item.</param>
    /// <param name="account">The provider's identifier for the account whose drive holds the item; the lookup uses that account's sign-in.</param>
    /// <param name="item">The provider's id for the folder or file; the drive root alias <c>root</c> is the drive root and needs no lookup.</param>
    /// <param name="cancellationToken">Cancelling abandons the lookup and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The path from the drive root, empty text for the drive root, and whether it is a file; <see cref="Permanent"/> when nothing has the id or the lookup failed.</returns>
    public static async Task<Result<ScopeTarget, ProviderError>> FindAsync(ICloudProvider provider, string account, RemoteItemId item, CancellationToken cancellationToken)
    {
        if (item.Value == DriveRootAlias) return new Ok<ScopeTarget, ProviderError>(new ScopeTarget(new RelativePath(string.Empty), IsFile: false));

        if (await provider.GetFolderPathAsync(account, item, cancellationToken) is not Ok<Option<RelativePath>, ProviderError> folder) return Unlisted();
        if (folder.Value is Option<RelativePath>.Some path) return new Ok<ScopeTarget, ProviderError>(new ScopeTarget(path.Value, IsFile: false));

        if (await provider.GetFileAsync(account, item, cancellationToken) is not Ok<Option<ProviderItem>, ProviderError> file) return Unlisted();

        return file.Value.Match<Result<ScopeTarget, ProviderError>>(
            found => new Ok<ScopeTarget, ProviderError>(new ScopeTarget(found.Path, IsFile: true)),
            () => new Fail<ScopeTarget, ProviderError>(new Permanent("The folder or file was not found in the drive.")));
    }

    private static Fail<ScopeTarget, ProviderError> Unlisted() => new(new Permanent("The folder or file could not be read."));
}
