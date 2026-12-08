using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.UI.Providers;
using AStarDev.CloudSync.UI.SyncScopes;

namespace AStarDev.CloudSync.UI.TestsUnit.TestSupport;

internal static class TestAccountSetup
{
    public static AccountSetupViewModels For(Func<IIpcClient> client, ScopeSelectionViewModel selection, AccountsViewModel accounts)
        => new(accounts, new ConnectViewModel(client, EnglishTexts.Create()), new FolderTreeViewModel(client, selection), selection, new ConnectionViewModel(client, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(10)));
}
