using AStarDev.CloudSync.Presentation.Platform;

namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

internal sealed class FakeFilePicker(string? chosen) : IFilePicker
{
    public Task<string?> PickOpenFileAsync(string title, CancellationToken cancellationToken) => PickSaveFileAsync(title, cancellationToken);

    public Task<string?> PickSaveFileAsync(string suggestedName, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(chosen);
    }
}
