using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// Remembers between runs that the user paused all syncing. It is daemon state, not a user setting, so <see cref="ISettingsStore"/> neither lists nor accepts it.
/// Failure is a <see cref="StoreError"/> value, never an exception; cancellation propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface ISyncPauseStore
{
    /// <summary>Reads whether syncing is paused.</summary>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns><see langword="false"/> for a database that was never paused; fails only with <see cref="StorageFailed"/>.</returns>
    Task<Result<bool, StoreError>> IsPausedAsync(CancellationToken cancellationToken);

    /// <summary>Records that syncing is paused. Safe to call twice.</summary>
    /// <param name="cancellationToken">Cancelling before the write completes leaves the old state.</param>
    /// <returns>Success, or <see cref="StorageFailed"/> with nothing written.</returns>
    Task<Result<Unit, StoreError>> PauseAsync(CancellationToken cancellationToken);

    /// <summary>Records that syncing is no longer paused. Safe to call twice or when never paused.</summary>
    /// <param name="cancellationToken">Cancelling before the write completes leaves the old state.</param>
    /// <returns>Success, or <see cref="StorageFailed"/> with nothing written.</returns>
    Task<Result<Unit, StoreError>> ResumeAsync(CancellationToken cancellationToken);
}
