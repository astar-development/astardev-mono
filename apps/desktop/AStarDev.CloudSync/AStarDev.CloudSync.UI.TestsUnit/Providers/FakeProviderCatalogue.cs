using AStarDev.CloudSync.UI.Providers;

namespace AStarDev.CloudSync.UI.TestsUnit.Providers;

internal sealed class FakeProviderCatalogue(params ProviderDescriptor[] descriptors) : IProviderCatalogue
{
    public IReadOnlyList<ProviderDescriptor> All => descriptors;

    public ProviderDescriptor Find(string providerType) => descriptors.FirstOrDefault(descriptor => descriptor.ProviderType == providerType) ?? new ProviderDescriptor(providerType, providerType, []);
}
