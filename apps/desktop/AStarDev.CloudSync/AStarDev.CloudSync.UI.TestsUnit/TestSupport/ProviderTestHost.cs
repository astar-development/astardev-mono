using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Providers;
using AStarDev.CloudSync.UI.SyncScopes;
using AStarDev.CloudSync.UI.TestsUnit.Providers;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.UI.TestsUnit.TestSupport;

internal sealed class ProviderTestHost : IDisposable
{
    private readonly IHost host;

    private ProviderTestHost(IHost host, FakeIpcClient client, IProviderCatalogue? catalogue, FakeUriLauncher launcher)
    {
        this.host = host;
        Client = client;
        Launcher = launcher;
        var localisation = host.Services.GetRequiredService<ILocalisationService>();
        Connect = new ConnectViewModel(() => client, localisation);
        Accounts = new AccountsViewModel(() => client);
        var selection = new ScopeSelectionViewModel(() => client, new FakeFolderPicker(null)) { AccountId = FakeIpcClient.KnownAccount };
        Folders = new FolderTreeViewModel(() => client, selection);
        Providers = new ProvidersViewModel(
            localisation,
            new AccountSetupViewModels(Accounts, Connect, Folders, selection, host.Services.GetRequiredService<ConnectionViewModel>()),
            host.Services.GetRequiredService<Func<INavigationService>>(),
            catalogue ?? OneDrive,
            new IpcProviderInsightsSource(new IpcProvidersSource(() => client), localisation, host.Services.GetRequiredService<ICultureService>()),
            launcher);
    }

    private static FakeProviderCatalogue OneDrive { get; } = new(new ProviderDescriptor("OneDrive", "OneDrive", [ProviderCapability.SelectiveSync, ProviderCapability.DeltaSync, ProviderCapability.Versioning, ProviderCapability.RecycleBin, ProviderCapability.SharedContent]));

    public FakeIpcClient Client { get; }

    public FakeUriLauncher Launcher { get; }

    public ConnectViewModel Connect { get; }

    public AccountsViewModel Accounts { get; }

    public FolderTreeViewModel Folders { get; }

    public ProvidersViewModel Providers { get; }

    public INavigationService Navigation => host.Services.GetRequiredService<INavigationService>();

    public static ProviderTestHost Create(FakeIpcClient client, IProviderCatalogue? catalogue = null)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddCloudSyncUi();
        var launcher = new FakeUriLauncher();
        builder.Services.AddSingleton<IUriLauncher>(launcher);

        return new ProviderTestHost(builder.Build(), client, catalogue, launcher);
    }

    public static AccountView Account(string name, string providerType = "OneDrive", AccountState state = AccountState.Connected) => new(Guid.NewGuid(), name, providerType, state);

    public static FakeIpcClient ClientWith(params AccountView[] accounts) => new([], available: true) { AccountsReply = new Ok<AccountsView, IpcError>(new AccountsView(accounts)) };

    public void Dispose() => host.Dispose();
}
