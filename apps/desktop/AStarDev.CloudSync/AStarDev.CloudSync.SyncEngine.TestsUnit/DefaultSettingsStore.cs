using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.SyncEngine.TestsUnit;

internal sealed class DefaultSettingsStore : ISettingsStore
{
    public Task<Result<IReadOnlyDictionary<string, string>, StoreError>> GetAllAsync(CancellationToken cancellationToken)
        => Task.FromResult<Result<IReadOnlyDictionary<string, string>, StoreError>>(new Ok<IReadOnlyDictionary<string, string>, StoreError>(new Dictionary<string, string>()));

    public Task<Result<Unit, StoreError>> SetAsync(string name, string value, CancellationToken cancellationToken) => throw new NotSupportedException();
}
