using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Presentation.Providers;

/// <summary>What a provider card is built from.</summary>
/// <param name="Account">What the daemon reported about the account.</param>
/// <param name="Descriptor">The provider's name and capabilities.</param>
/// <param name="Insights">The figures shown on the card.</param>
/// <param name="Health">The account's health when the card is built, already decided by the screen.</param>
internal sealed record ProviderCardModel(AccountView Account, ProviderDescriptor Descriptor, ProviderInsights Insights, ProviderHealthViewModel Health);
