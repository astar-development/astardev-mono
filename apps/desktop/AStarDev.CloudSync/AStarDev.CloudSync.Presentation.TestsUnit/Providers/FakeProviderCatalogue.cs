using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

namespace AStarDev.CloudSync.Presentation.TestsUnit.Providers;

internal sealed class FakeProviderCatalogue(params ProviderDescriptor[] descriptors) : IProviderCatalogue
{
    public IReadOnlyList<ProviderDescriptor> All => descriptors;

    public ProviderDescriptor Find(string providerType) => descriptors.FirstOrDefault(descriptor => descriptor.ProviderType == providerType) ?? new ProviderDescriptor(providerType, providerType, []);
}
