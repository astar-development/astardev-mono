namespace AStarDev.CloudSync.IPC;

/// <summary>What happened to one chosen copy. Its path comes from the user's files, so <see cref="ToString"/> is redacted.</summary>
/// <param name="ItemId">The copy's <see cref="DuplicateCopyView.ItemId"/>.</param>
/// <param name="Path">Where the file sits below the sync root, with <c>/</c> separators; empty when the group no longer holds it.</param>
/// <param name="Outcome">Whether it went to the trash, and why not when it did not.</param>
/// <param name="Detail">What the trash reported for <see cref="DuplicateRemovalOutcome.TrashFailed"/>, or the store's failure for <see cref="DuplicateRemovalOutcome.Failed"/>; otherwise <see langword="null"/>.</param>
public sealed record DuplicateCopyRemovalView(Guid ItemId, string Path, DuplicateRemovalOutcome Outcome, string? Detail = null)
{
    /// <summary>Returns a redacted form, because the path comes from the user's files.</summary>
    public override string ToString() => $"DuplicateCopyRemovalView({Outcome})";
}
