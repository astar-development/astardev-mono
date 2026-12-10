using AStarDev.CloudSync.Presentation.Providers;
namespace AStarDev.CloudSync.Presentation.Providers;

/// <summary>The figures of one account's card, as ready-made lines.</summary>
/// <param name="Health"><see cref="ProviderHealth.Warning"/> when operations failed, otherwise <see cref="ProviderHealth.Healthy"/>. Never <see cref="ProviderHealth.Syncing"/>: the screen shows that from the live queue, below a warning. Sign-in expiry always overrides it.</param>
/// <param name="LastSyncText">Ready-made last sync line.</param>
/// <param name="StorageText">Ready-made storage consumption line.</param>
/// <param name="RecentActivityText">Ready-made recent activity line.</param>
internal sealed record ProviderInsights(ProviderHealth Health, string LastSyncText, string StorageText, string RecentActivityText);
