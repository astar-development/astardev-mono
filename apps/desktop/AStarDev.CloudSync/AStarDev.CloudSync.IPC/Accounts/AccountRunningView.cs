namespace AStarDev.CloudSync.IPC;

/// <summary>How many of one account's operations execute now, against how many the account allows at once, so the UI can show every account making progress.</summary>
/// <param name="AccountId">Identifies the account, the same as <see cref="AccountView.Id"/>.</param>
/// <param name="DisplayName">The account's name as the provider shows it, such as the sign-in address.</param>
/// <param name="Running">The account's operations executing now, across all its jobs; zero when none runs.</param>
/// <param name="MaxConcurrentOperations">The most of the account's operations that run at once, as set by <see cref="SetAccountConcurrency"/>.</param>
public sealed record AccountRunningView(Guid AccountId, string DisplayName, int Running, int MaxConcurrentOperations);
