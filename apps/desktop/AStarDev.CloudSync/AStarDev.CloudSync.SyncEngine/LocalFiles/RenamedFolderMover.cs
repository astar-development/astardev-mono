using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Moves the local copies of remotely renamed folders, and of remotely renamed files selected on their own. It runs after the changes are applied and before planning. It only ever moves: nothing is deleted, replaced or merged.</summary>
internal sealed class RenamedFolderMover(ISyncJobStore jobs, IFolderMoveStore moves, ILocalFileStore files, JobDiskGate gate, ILogger<RenamedFolderMover> logger)
{
    /// <summary>Carries out the moves a job owes, oldest first, stopping at the first the disk refuses, which is tried again next time. Nothing is moved while an operation of the job is still running.</summary>
    /// <param name="syncJobId">The job whose folders to move.</param>
    /// <param name="cancellationToken">Cancelling stops before the next move and surfaces as <see cref="OperationCanceledException"/>; the rest stay owed.</param>
    /// <returns><see langword="true"/> when nothing is owed any more; <see langword="false"/> while a move is still owed, when the job must not be planned; or the <see cref="StoreError"/> that stopped the work.</returns>
    public async Task<Result<bool, StoreError>> RunAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
    {
        using var held = await gate.EnterAsync(syncJobId, cancellationToken).ConfigureAwait(false);

        return await moves.ListAsync(syncJobId, cancellationToken).BindAsync(owed => owed switch
        {
            { Moves.Count: 0 } => Task.FromResult<Result<bool, StoreError>>(new Ok<bool, StoreError>(true)),
            { HasRunningOperations: true } => Task.FromResult<Result<bool, StoreError>>(new Ok<bool, StoreError>(false)),
            _ => jobs.GetAsync(syncJobId, cancellationToken).BindAsync(job => MoveAsync(job, owed.Moves, cancellationToken))
        }).ConfigureAwait(false);
    }

    private async Task<Result<bool, StoreError>> MoveAsync(SyncJob job, IReadOnlyList<FolderMove> owed, CancellationToken cancellationToken)
    {
        foreach (var move in owed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (files.MoveFolder(job.LocalRootPath, move.From, move.To) is Fail<Unit, ProviderError> failure)
            {
                // shortcut: a refused move holds the whole job and is only logged; surface it in the UI if users hit it.
                EngineLog.FolderNotMoved(logger, move.From.Value, move.To.Value, job.Id.Value, failure.Error.Value, ErrorInfo.CodeOf(failure.Error.Value));

                return new Ok<bool, StoreError>(false);
            }

            if (await moves.CompleteAsync(job.Id, move, cancellationToken).ConfigureAwait(false) is Fail<Unit, StoreError> fail) return new Fail<bool, StoreError>(fail.Error);
        }

        return new Ok<bool, StoreError>(true);
    }
}
