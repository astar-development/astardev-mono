using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>
/// Watches one job's local root and records what it sees as <c>Local</c> snapshots. It decides nothing: no operation is created and no file is touched. A file outside every scope of the job is not recorded, so it can never be uploaded.
/// It scans the whole root at start, scans the changed paths once the disk has been quiet for <see cref="LocalObservationOptions.Debounce"/>, and scans the whole root again after the watcher overflows.
/// </summary>
internal sealed class LocalObserver(ILocalFileSystem fileSystem, ILocalObservationStore store, ISyncScopeStore scopes, IFolderMoveStore moves, JobDiskGate gate, IOptions<LocalObservationOptions> options, TimeProvider timeProvider, ILogger<LocalObserver> logger)
{
    private const int BatchSize = 500;
    private const int MaxFingerprintParallelism = 4;

    /// <summary>Observes the job until cancelled.</summary>
    /// <param name="job">The job whose <see cref="SyncJob.LocalRootPath"/> to observe.</param>
    /// <param name="cancellationToken">Cancelling stops the watcher and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Only a failure: <see cref="FileSystemFailed"/> when the root cannot be watched or the first scan cannot read it, or <see cref="ObservationStoreFailed"/> when the first scan cannot be stored. A later scan that fails is logged and the whole root is scanned again at the next
    /// change.</returns>
    public async Task<Result<Unit, LocalObservationError>> RunAsync(SyncJob job, CancellationToken cancellationToken)
    {
        var pending = new PendingChanges();

        return fileSystem.Watch(job.LocalRootPath, pending.Add) switch
        {
            Ok<IDisposable, LocalObservationError> watching => await ObserveAsync(job, pending, watching.Value, cancellationToken),
            Fail<IDisposable, LocalObservationError> fail => new Fail<Unit, LocalObservationError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    /// <summary>Records a file a download has just written, so no later scan has to read it. Only what the disk shows is recorded: the known hash is used while the file is still as written, a file changed since is read, and one changed while being recorded is scanned again.</summary>
    /// <param name="job">The job the file was downloaded for.</param>
    /// <param name="written">The file as the download wrote it.</param>
    /// <param name="cancellationToken">Cancelling abandons the recording and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>A task that completes once the file is recorded. A failure is only logged: the watcher still reports the file, so a later scan records it.</returns>
    public async Task RecordDownloadAsync(SyncJob job, LocalSnapshot written, CancellationToken cancellationToken)
    {
        var recorded = await WithScopesAsync(job, observed => ScanTogetherAsync(job, [written.Path], observed, cancellationToken, written), cancellationToken);
        // A scan that saw a change during the write above may have been overwritten by it, so look once more.
        if (recorded is Ok<Unit, LocalObservationError> && !await HoldsAsync(job.LocalRootPath, written, cancellationToken)) recorded = await ScanAsync(job, written.Path, cancellationToken);
        if (recorded is Fail<Unit, LocalObservationError> failed) EngineLog.DownloadNotRecorded(logger, written.Path.Value, job.Id.Value, failed.Error.Value, ErrorInfo.CodeOf(failed.Error.Value));
    }

    private async Task<bool> HoldsAsync(string root, LocalSnapshot written, CancellationToken cancellationToken)
        => await fileSystem.ListFilesAsync(root, written.Path, cancellationToken) is Ok<IReadOnlyList<LocalFile>, LocalObservationError> { Value: [var file] } && IsAsWritten(file, written);

    private static bool IsAsWritten(LocalFile file, LocalSnapshot written)
        => file.Path == written.Path && file.Size == written.Size && file.ModifiedUtc == written.ModifiedUtc && file.Identity.ToNullable() == written.Identity;

    /// <summary>Compares the disk with what is stored for a subtree and records the difference.</summary>
    /// <param name="job">The job whose root to scan.</param>
    /// <param name="subtree">A file or folder relative to the root; empty scans the whole root.</param>
    /// <param name="cancellationToken">Cancelling stops before the next batch is stored and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success, also when nothing changed, so scanning twice is safe; or the reason the disk or the store failed, including the scopes of the job that cannot be read. A file that cannot be read for its digest is logged and left for the next scan.</returns>
    public async Task<Result<Unit, LocalObservationError>> ScanAsync(SyncJob job, RelativePath subtree, CancellationToken cancellationToken)
        => await WithScopesAsync(job, observed => ScanTogetherAsync(job, [subtree], observed, cancellationToken), cancellationToken);

    // The job is held from reading its scopes to recording, so a folder rename cannot rewrite either side in between.
    private async Task<Result<Unit, LocalObservationError>> WithScopesAsync(SyncJob job, Func<Func<RelativePath, bool>, Task<Result<Unit, LocalObservationError>>> scan, CancellationToken cancellationToken)
    {
        using var held = await gate.EnterAsync(job.Id, cancellationToken);

        return await scopes.ListAsync(job.Id, cancellationToken) switch
        {
            Ok<IReadOnlyList<SyncScope>, StoreError> selected => await WithMovesAsync(job, selected.Value, scan, cancellationToken),
            Fail<IReadOnlyList<SyncScope>, StoreError> fail => new Fail<Unit, LocalObservationError>(new ObservationStoreFailed(fail.Error)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    // Both ends of an owed folder move are left alone: the index already has the new paths and the disk still has the old ones.
    private async Task<Result<Unit, LocalObservationError>> WithMovesAsync(SyncJob job, IReadOnlyList<SyncScope> selected, Func<Func<RelativePath, bool>, Task<Result<Unit, LocalObservationError>>> scan, CancellationToken cancellationToken)
        => await moves.ListAsync(job.Id, cancellationToken) switch
        {
            Ok<PendingFolderMoves, StoreError> owed => await scan(path => ScopeCoverage.Covers(selected, path) && !IsMoving(owed.Value.Moves, path)),
            Fail<PendingFolderMoves, StoreError> fail => new Fail<Unit, LocalObservationError>(new ObservationStoreFailed(fail.Error)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private static bool IsMoving(IReadOnlyList<FolderMove> owed, RelativePath path)
        => owed.Any(move => IsAtOrBelow(path, move.From) || IsAtOrBelow(path, move.To));

    private static bool IsAtOrBelow(RelativePath path, RelativePath folder)
        => path == folder || path.Value.StartsWith($"{folder.Value}/", StringComparison.Ordinal);

    // The stored files are read before the disk is listed, so a file recorded while the disk is being listed is never mistaken for a deleted one.
    private async Task<Result<Unit, LocalObservationError>> ScanTogetherAsync(SyncJob job, IReadOnlyList<RelativePath> subtrees, Func<RelativePath, bool> observed, CancellationToken cancellationToken, LocalSnapshot? downloaded = null)
        => await store.ListPresentAsync(job.Id, subtrees, cancellationToken) switch
        {
            Ok<IReadOnlyList<LocalSnapshot>, StoreError> ok => await CompareAsync(job, subtrees, observed, ok.Value.Where(snapshot => observed(snapshot.Path)).ToDictionary(snapshot => snapshot.Path), downloaded, cancellationToken),
            Fail<IReadOnlyList<LocalSnapshot>, StoreError> fail => new Fail<Unit, LocalObservationError>(new ObservationStoreFailed(fail.Error)),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<Unit, LocalObservationError>> CompareAsync(SyncJob job, IReadOnlyList<RelativePath> subtrees, Func<RelativePath, bool> observed, Dictionary<RelativePath, LocalSnapshot> stored, LocalSnapshot? downloaded, CancellationToken cancellationToken)
    {
        var disk = new List<LocalFile>();

        foreach (var subtree in subtrees)
        {
            switch (await fileSystem.ListFilesAsync(job.LocalRootPath, subtree, cancellationToken))
            {
                case Ok<IReadOnlyList<LocalFile>, LocalObservationError> ok:
                    disk.AddRange(ok.Value.Where(file => observed(file.Path)));
                    break;
                case Fail<IReadOnlyList<LocalFile>, LocalObservationError> fail:
                    return new Fail<Unit, LocalObservationError>(fail.Error);
            }
        }

        return await ApplyDifferenceAsync(job, [.. disk.DistinctBy(file => file.Path)], stored, downloaded, cancellationToken);
    }

    private async Task<Result<Unit, LocalObservationError>> ApplyDifferenceAsync(SyncJob job, IReadOnlyList<LocalFile> disk, Dictionary<RelativePath, LocalSnapshot> stored, LocalSnapshot? downloaded, CancellationToken cancellationToken)
    {
        var present = await FingerprintChangedAsync(job, disk, stored, downloaded, cancellationToken);
        var onDisk = disk.Select(file => file.Path).ToHashSet();
        var deleted = stored.Keys.Where(path => !onDisk.Contains(path)).ToList();

        return await RecordAsync(job, present, deleted, cancellationToken);
    }

    private async Task<Result<Unit, LocalObservationError>> ObserveAsync(SyncJob job, PendingChanges pending, IDisposable watching, CancellationToken cancellationToken)
    {
        using var stopWatching = watching;
        if (await ScanAsync(job, default, cancellationToken) is Fail<Unit, LocalObservationError> failure) return failure;

        while (true)
        {
            await pending.WaitAsync(cancellationToken);
            if (!pending.HasChanges) continue;

            await QuietAsync(pending, cancellationToken);
            var (overflowed, paths) = pending.Take();
            if (await ScanChangesAsync(job, overflowed, paths, cancellationToken) is Fail<Unit, LocalObservationError> failed)
            {
                EngineLog.LocalObservationFailed(logger, job.Id.Value, failed.Error.Value, ErrorInfo.CodeOf(failed.Error.Value));
                pending.RequestRescan();
            }
        }
    }

    private async Task QuietAsync(PendingChanges pending, CancellationToken cancellationToken)
    {
        long seen;

        do
        {
            seen = pending.Count;
            await Task.Delay(options.Value.Debounce > TimeSpan.Zero ? options.Value.Debounce : TimeSpan.Zero, timeProvider, cancellationToken);
        }
        while (pending.Count != seen);
    }

    private async Task<Result<Unit, LocalObservationError>> ScanChangesAsync(SyncJob job, bool overflowed, IReadOnlyList<RelativePath> paths, CancellationToken cancellationToken)
    {
        if (overflowed) return await ScanAsync(job, default, cancellationToken);

        return await WithScopesAsync(job, observed => ScanBatchesAsync(job, paths, observed, cancellationToken), cancellationToken);
    }

    private async Task<Result<Unit, LocalObservationError>> ScanBatchesAsync(SyncJob job, IReadOnlyList<RelativePath> paths, Func<RelativePath, bool> observed, CancellationToken cancellationToken)
    {
        foreach (var batch in paths.Chunk(BatchSize))
        {
            if (await ScanBatchAsync(job, batch, observed, cancellationToken) is Fail<Unit, LocalObservationError> failure) return failure;
        }

        return new Ok<Unit, LocalObservationError>(Unit.Instance);
    }

    private async Task<Result<Unit, LocalObservationError>> ScanBatchAsync(SyncJob job, IReadOnlyList<RelativePath> batch, Func<RelativePath, bool> observed, CancellationToken cancellationToken)
    {
        var together = await ScanTogetherAsync(job, batch, observed, cancellationToken);
        if (together is Ok<Unit, LocalObservationError> || batch.Count == 1) return together;

        // One bad path fails the whole batch, so go path by path to record everything before it.
        foreach (var path in batch)
        {
            if (await ScanTogetherAsync(job, [path], observed, cancellationToken) is Fail<Unit, LocalObservationError> failure) return failure;
        }

        return new Ok<Unit, LocalObservationError>(Unit.Instance);
    }

    private async Task<List<LocalSnapshot>> FingerprintChangedAsync(SyncJob job, IReadOnlyList<LocalFile> disk, Dictionary<RelativePath, LocalSnapshot> stored, LocalSnapshot? downloaded, CancellationToken cancellationToken)
    {
        var changed = disk.Where(file => !stored.TryGetValue(file.Path, out var last) || last.Size != file.Size || !ModifiedTimes.Same(last.ModifiedUtc, file.ModifiedUtc) || last.Identity != file.Identity.ToNullable()).ToList();
        var fingerprints = new Result<ContentFingerprint, LocalObservationError>[changed.Count];
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Parallelism(options.Value), CancellationToken = cancellationToken };
        await Parallel.ForAsync(0, changed.Count, parallel, async (index, token) => fingerprints[index] = downloaded is { Fingerprint: { } hashed } && IsAsWritten(changed[index], downloaded)
            ? new Ok<ContentFingerprint, LocalObservationError>(hashed)
            : await fileSystem.FingerprintAsync(job.LocalRootPath, changed[index].Path, token));
        var present = new List<LocalSnapshot>();

        for (var index = 0; index < changed.Count; index++)
        {
            var file = changed[index];
            switch (fingerprints[index])
            {
                case Ok<ContentFingerprint, LocalObservationError> ok:
                    present.Add(new LocalSnapshot(file.Path, file.Size, file.ModifiedUtc, file.Identity.ToNullable(), ok.Value));
                    break;
                case Fail<ContentFingerprint, LocalObservationError> fail:
                    SyncLog.TemporaryFileLock(logger, file.Path.Value, job.Id.Value, fail.Error.Value?.ToString() ?? string.Empty, ErrorInfo.CodeOf(fail.Error.Value));
                    break;
            }
        }

        return present;
    }

    private static int Parallelism(LocalObservationOptions observation) => Math.Clamp(observation.FingerprintParallelism, 1, MaxFingerprintParallelism);

    private async Task<Result<Unit, LocalObservationError>> RecordAsync(SyncJob job, List<LocalSnapshot> present, List<RelativePath> deleted, CancellationToken cancellationToken)
    {
        var observedUtc = timeProvider.GetUtcNow();

        foreach (var chunk in present.Chunk(BatchSize))
        {
            if (await store.RecordAsync(job.Id, chunk, [], observedUtc, cancellationToken) is Fail<Unit, StoreError> failure) return new Fail<Unit, LocalObservationError>(new ObservationStoreFailed(failure.Error));
        }

        foreach (var chunk in deleted.Chunk(BatchSize))
        {
            if (await store.RecordAsync(job.Id, [], chunk, observedUtc, cancellationToken) is Fail<Unit, StoreError> failure) return new Fail<Unit, LocalObservationError>(new ObservationStoreFailed(failure.Error));
        }

        return new Ok<Unit, LocalObservationError>(Unit.Instance);
    }

    private sealed class PendingChanges
    {
        private readonly Lock gate = new();
        private readonly HashSet<RelativePath> paths = [];
        private readonly SemaphoreSlim signal = new(0);
        private bool overflowed;
        private long count;

        public long Count => Volatile.Read(ref count);

        public bool HasChanges
        {
            get
            {
                lock (gate) return overflowed || paths.Count > 0;
            }
        }

        public void Add(LocalFileEvent fileEvent)
        {
            lock (gate)
            {
                switch (fileEvent.Value)
                {
                    case Touched touched:
                        paths.Add(touched.Path);
                        break;
                    case Overflowed:
                        overflowed = true;
                        break;
                }

                count++;
                signal.Release();
            }
        }

        public void RequestRescan()
        {
            lock (gate) overflowed = true;
        }

        public Task WaitAsync(CancellationToken cancellationToken) => signal.WaitAsync(cancellationToken);

        public (bool Overflowed, IReadOnlyList<RelativePath> Paths) Take()
        {
            lock (gate)
            {
                var taken = (overflowed, (IReadOnlyList<RelativePath>)[.. paths]);
                overflowed = false;
                paths.Clear();
                while (signal.Wait(0)) { }

                return taken;
            }
        }
    }
}
