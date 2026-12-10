using AStarDev.CloudSync.Presentation.Platform;

namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

internal sealed class FakeFolderPicker(string? chosen) : IFolderPicker
{
    public Task<string?> PickFolderAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(chosen);
    }
}
