namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon to save one setting. Answered with <see cref="CommandOutcome.Accepted"/> once stored, or <see cref="CommandOutcome.Rejected"/>
/// with a message the UI can show as it is (unknown setting, value not allowed, database failure).
/// </summary>
/// <param name="Name">The setting to change.</param>
/// <param name="Value">The new value, in the form the setting documents.</param>
public sealed record SetSetting(string Name, string Value) : ICommand
{
    /// <summary>
    /// The only values the daemon accepts for the <c>scheduler.extra-operations</c> setting, smallest first: how many operations may run on top of the one every account with work always gets.
    /// 0 means one operation per account. A copy of the daemon's own list, because the UI may not reference Ports; a test keeps the two equal.
    /// </summary>
    public static IReadOnlyList<int> ExtraParallelOperationsAllowedValues { get; } = [0, 1, 2, 4, 6, 8];
}
