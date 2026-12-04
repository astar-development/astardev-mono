using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for conflicts and dead letters that need a decision.</summary>
internal sealed class SyncRecoveryRoutes(ConflictsQuery conflicts, DeadLettersQuery deadLetters, RetryOperationHandler retryOperation, IgnoreOperationHandler ignoreOperation, ResolveAllDeadLettersHandler resolveAllDeadLetters, ResolveConflictHandler resolveConflict) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<GetConflicts, ConflictsView>(conflicts.HandleAsync);
        server.MapQuery<GetDeadLetters, DeadLettersView>(deadLetters.HandleAsync);
        server.MapCommand<RetryOperation>(retryOperation.HandleAsync);
        server.MapCommand<IgnoreOperation>(ignoreOperation.HandleAsync);
        server.MapCommand<ResolveAllDeadLetters>(resolveAllDeadLetters.HandleAsync);
        server.MapCommand<ResolveConflict>(resolveConflict.HandleAsync);
    }
}
