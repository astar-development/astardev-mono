namespace AStarDev.CloudSync.Ports;

/// <summary>The local folder moves a job still owes.</summary>
/// <param name="Moves">The moves, in the order they must be carried out.</param>
/// <param name="HasRunningOperations">Whether an operation of the job is still running, so the disk must not be moved under it yet.</param>
public sealed record PendingFolderMoves(IReadOnlyList<FolderMove> Moves, bool HasRunningOperations);
